using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor
{
    // Why there can't be a preview of an object.
    internal enum PreviewObstacle
    {
        None,
        NoObject,
        PlayMode,
        // A prefab file.
        NotInScene,
        // No chain and no constraint.
        NothingToPreview,
        // The Animation window or Timeline is showing something.
        OtherPreview
    }

    // Simulates one character in the Scene view without Play Mode, until it isn't selected any more, unless something keeps it.
    // Nothing of it stays in the scene, and nothing runs or listens while it is off. A test motion can move the character in it. Other
    // tools can pause it: see YaspPreview.
    internal sealed class CharacterPreview : ScriptableSingleton<CharacterPreview>
    {
        private readonly StrayPoses _stray = new StrayPoses();
        // What keeps it running while something else is selected, such as a tool that is open.
        private readonly List<object> _keepers = new List<object>();
        // What the simulation writes and what the test motion moves, without any twice.
        private readonly List<Transform> _moved = new List<Transform>();
        private readonly HashSet<Transform> _movedSet = new HashSet<Transform>();
        private PreviewSimulation _simulation;
        private PreviewPoses _poses;
        private YaspSettings _settings;
        private DropWatch _drops;
        private TestMotion _motion;
        private float _speed = 1f;
        private double _time;
        private bool _needsBuild;

        // It was started, stopped or paused, or goes on after a pause.
        public event Action Changed;

        // Also while it is paused.
        public bool IsOn => _simulation != null;

        // The scene has its own poses until it goes on.
        public bool IsPaused { get; private set; }

        public bool IsRunning => IsOn && !IsPaused;

        // How fast it runs: 1 is as fast as time passes, 0 stands still. 1 again for every new preview.
        public float Speed
        {
            get => _speed;
            set => _speed = float.IsNaN(value) ? 1f : Mathf.Max(value, 0f);
        }

        // Moves the character in every frame before the simulation, until another one replaces it or the preview stops. Null: none.
        public TestMotion Motion => _motion;

        // The object at the top of the scene that everything is simulated below.
        public Transform Root { get; private set; }

        // For grabbing chains of the preview. Null while it is off or paused.
        public Hands Hands => IsPaused ? null : _simulation?.Hands;

        // Counts the previews that were started, so that whoever started one can tell whether it is still that one.
        public int Session { get; private set; }

        // Whether anything keeps it running while something else is selected.
        public bool IsKept => _keepers.Count > 0;

        // What is in the way of a preview of an object at the top of a scene. Play Mode simulates by itself.
        public static PreviewObstacle FindObstacle(Transform root)
        {
            if (root == null) return PreviewObstacle.NoObject;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return PreviewObstacle.PlayMode;
            if (EditorUtility.IsPersistent(root)) return PreviewObstacle.NotInScene;
            if (root.GetComponentInChildren<YaspChain>(true) == null && root.GetComponentInChildren<YaspConstraint>(true) == null)
                return PreviewObstacle.NothingToPreview;
            return !instance.IsRunning && AnimationMode.InAnimationMode() ? PreviewObstacle.OtherPreview : PreviewObstacle.None;
        }

        // Whether there is something to simulate, also while the Animation window or Timeline shows something.
        public static bool CanShow(Transform root)
        {
            PreviewObstacle obstacle = FindObstacle(root);
            return obstacle == PreviewObstacle.None || obstacle == PreviewObstacle.OtherPreview;
        }

        // Nothing happens if the Animation window or Timeline is already showing something, as that could be a recording. Also runs while
        // another tool has paused the previews of this character, as only the user starts one then.
        public void Show(Transform root)
        {
            Stop();
            _speed = 1f;
            if (root == null || EditorApplication.isPlayingOrWillChangePlaymode || AnimationMode.InAnimationMode()) return;
            Root = root;
            YaspPreview.Overrule(root);
            _simulation = new PreviewSimulation(root);
            _poses = new PreviewPoses(root, _stray);
            _needsBuild = true;
            _time = EditorApplication.timeSinceStartup;
            Session++;
            Listen();
            TellChanged();
        }

        // After another tool has paused the previews of a character, or has ended that.
        internal void TakePauses()
        {
            bool isPaused = IsOn && YaspPreview.HasToWait(Root);
            if (isPaused == IsPaused) return;
            IsPaused = isPaused;
            if (isPaused) PutBack();
            _time = EditorApplication.timeSinceStartup;
            Repaint();
            TellChanged();
        }

        private void TellChanged()
        {
            Changed?.Invoke();
            YaspPreview.TellChanged();
        }

        // Selecting something else doesn't stop it until Release, also a preview that starts later. Nothing happens if it is already
        // kept by the same one.
        public void Keep(object keeper)
        {
            if (!_keepers.Contains(keeper)) _keepers.Add(keeper);
        }

        public void Release(object keeper) => _keepers.Remove(keeper);

        // Only while it runs. The preview disposes of it when it is replaced or the preview stops. What the last one moved goes back,
        // and the next frame starts with what this one moves.
        public void SetMotion(TestMotion motion)
        {
            if (ReferenceEquals(motion, _motion)) return;
            TestMotion old = _motion;
            _motion = IsOn ? motion : null;
            try
            {
                _poses?.Leave();
                _needsBuild = true;
            }
            finally
            {
                old?.Dispose();
                if (!IsOn) motion?.Dispose();
            }
        }

        // Starts again from the poses without the preview, as if it had just started, with the test motion from its beginning. It
        // doesn't stop: whoever started or keeps it still does.
        public void Restart()
        {
            if (!IsOn) return;
            _poses.Leave();
            _simulation.Dispose();
            _simulation = new PreviewSimulation(Root);
            _motion?.Restart();
            _needsBuild = true;
            _time = EditorApplication.timeSinceStartup;
            Repaint();
        }

        // Whether it goes on with these objects selected.
        internal bool StaysWith(GameObject[] selected)
        {
            if (Root == null) return false;
            if (IsKept) return true;
            foreach (GameObject obj in selected)
                if (_simulation.Uses(obj.transform)) return true;
            return false;
        }

        public void Stop()
        {
            if (!IsOn) return;
            StopListening();
            PreviewPoses poses = _poses;
            PreviewSimulation simulation = _simulation;
            TestMotion motion = _motion;
            _poses = null;
            _simulation = null;
            _motion = null;
            _speed = 1f;
            _settings = null;
            Root = null;
            IsPaused = false;
            try
            {
                poses.Leave();
            }
            finally
            {
                simulation.Dispose();
                motion?.Dispose();
            }
            Repaint();
            TellChanged();
        }

        // Gives the scene its own poses until the next frame of the preview. For whatever reads or saves the scene.
        public void PutBack() => _poses?.Leave();

        // Runs something that reads the scene, which has its own poses meanwhile, and shows the preview again right after it. PutBack
        // would do for that too, but the preview then starts to show its poses anew in the next frame, and the Scene view can flicker.
        // Only poses are written here, as in every frame of the preview, so nobody hears of a change of the scene.
        public void WithOwnPoses(Action read)
        {
            PreviewPoses poses = _poses;
            if (poses != null)
            {
                if (poses.LostMarks) poses.Leave();
                poses.FixCopies();
            }
            if (poses == null || !poses.IsOn)
            {
                read();
                return;
            }
            Transform[] moved = Moved().Where(obj => obj != null).ToArray();
            LocalPose[] shown = Array.ConvertAll(moved, PreviewPoses.Read);
            poses.PutBack();
            try
            {
                read();
            }
            finally
            {
                if (poses.IsOn)
                {
                    for (int i = 0; i < moved.Length; i++)
                        if (moved[i] != null) PreviewPoses.Write(moved[i], shown[i]);
                    // Setting a rotation can change its last bits, which must not count as a change of the user.
                    poses.Remember();
                }
            }
        }

        // The pose of an object without the preview.
        public LocalPose ReadOriginal(Transform obj) => IsOn ? _poses.ReadOriginal(obj) : PreviewPoses.Read(obj);

        // DeltaTime: the time that passed. Speed changes how much of it the preview runs.
        internal void Advance(float deltaTime)
        {
            // Nothing tells when the character gets another parent.
            TakePauses();
            if (!IsRunning) return;
            deltaTime *= _speed;
            if (_poses.LostMarks) _poses.Leave();
            _poses.FixCopies();
            bool hasChanged = _simulation.FindChanges();

            // Every frame starts from the poses of the scene, so nothing adds up, and what is switched off goes back to them.
            _poses.PutBack();
            if (hasChanged || _needsBuild || !_poses.IsOn)
            {
                _needsBuild = false;
                _settings = SettingsFile.Find();
                _simulation.Build(_poses.FindOriginals());
                IReadOnlyList<Transform> moved = Moved();
                if (_poses.IsOn && !_poses.Has(moved)) _poses.Leave();
                if (!_poses.IsOn && !_poses.Enter(moved))
                {
                    Stop();
                    return;
                }
            }
            // From the poses of the scene, like an animation, which the simulation then starts from.
            _motion?.Move(deltaTime);
            _simulation.Run(deltaTime, _settings != null ? _settings.StepRule : StepRule.Default);
            if (_poses.Remember()) Repaint();
        }

        private IReadOnlyList<Transform> Moved()
        {
            if (_motion == null) return _simulation.Bones;
            _moved.Clear();
            _movedSet.Clear();
            foreach (Transform bone in _simulation.Bones)
                if (_movedSet.Add(bone)) _moved.Add(bone);
            foreach (Transform obj in _motion.Objects)
                if (obj != null && _movedSet.Add(obj)) _moved.Add(obj);
            return _moved;
        }

        private void Update()
        {
            double time = EditorApplication.timeSinceStartup;
            float deltaTime = (float)(time - _time);
            _time = time;
            if (Root == null || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Stop();
                return;
            }
            try
            {
                Advance(deltaTime);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, Root);
                Stop();
            }
        }

        private static void Repaint()
        {
            // Also draws the Game view. The time that the simulation may take in one frame is limited, so a slow one doesn't matter.
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }

        private void Listen()
        {
            EditorApplication.update += Update;
            EditorApplication.hierarchyChanged += Rebuild;
            ObjectChangeEvents.changesPublished += OnChangesPublished;
            Undo.postprocessModifications += LeaveOutPoses;
            Undo.undoRedoPerformed += TakeChanges;
            PrefabUtility.prefabInstanceUpdated += OnPrefabUpdated;

            // For these the scene only needs its own poses for a moment.
            EditorSceneManager.sceneSaving += OnSceneSaving;
            PrefabStage.prefabSaving += OnPrefabSaving;
            PrefabUtility.prefabInstanceReverting += OnPrefabSaving;
            _drops = new DropWatch(PutBack);

            Selection.selectionChanged += StopUnlessSelected;
            EditorSceneManager.sceneClosing += OnSceneClosing;
            PrefabStage.prefabStageOpened += OnPrefabStageChanging;
            PrefabStage.prefabStageClosing += OnPrefabStageChanging;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.wantsToQuit += OnWantsToQuit;
            EditorApplication.quitting += Stop;
        }

        private void StopListening()
        {
            EditorApplication.update -= Update;
            EditorApplication.hierarchyChanged -= Rebuild;
            ObjectChangeEvents.changesPublished -= OnChangesPublished;
            Undo.postprocessModifications -= LeaveOutPoses;
            Undo.undoRedoPerformed -= TakeChanges;
            PrefabUtility.prefabInstanceUpdated -= OnPrefabUpdated;
            EditorSceneManager.sceneSaving -= OnSceneSaving;
            PrefabStage.prefabSaving -= OnPrefabSaving;
            PrefabUtility.prefabInstanceReverting -= OnPrefabSaving;
            _drops.Dispose();
            Selection.selectionChanged -= StopUnlessSelected;
            EditorSceneManager.sceneClosing -= OnSceneClosing;
            PrefabStage.prefabStageOpened -= OnPrefabStageChanging;
            PrefabStage.prefabStageClosing -= OnPrefabStageChanging;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= Stop;
            EditorApplication.wantsToQuit -= OnWantsToQuit;
            EditorApplication.quitting -= Stop;
        }

        private void OnDisable()
        {
            Stop();
            _stray.Clear();
        }

        private void Rebuild() => _needsBuild = true;

        // For added and removed components. The hierarchy stays the same then.
        private void OnChangesPublished(ref ObjectChangeEventStream stream)
        {
            for (int i = 0; i < stream.length; i++)
            {
                ObjectChangeKind kind = stream.GetEventType(i);
                if (kind == ObjectChangeKind.ChangeGameObjectStructure || kind == ObjectChangeKind.ChangeGameObjectStructureHierarchy) Rebuild();
            }
        }

        private UndoPropertyModification[] LeaveOutPoses(UndoPropertyModification[] modifications) =>
            Array.Exists(modifications, modification => _poses.Controls(modification.currentValue))
                ? Array.FindAll(modifications, modification => !_poses.Controls(modification.currentValue))
                : modifications;

        private void TakeChanges()
        {
            if (!_poses.TakeChanges()) return;
            // The marks still have the old poses, so the next frame has to set them again.
            _poses.Leave();
            _stray.Fix();
        }

        private void OnPrefabUpdated(GameObject instance) => TakeChanges();

        private void OnSceneSaving(Scene scene, string path) => PutBack();

        private void OnPrefabSaving(GameObject prefab) => PutBack();

        private void StopUnlessSelected()
        {
            if (!StaysWith(Selection.gameObjects)) Stop();
        }

        private void OnSceneClosing(Scene scene, bool isRemoved)
        {
            if (Root == null || Root.gameObject.scene == scene) Stop();
        }

        private void OnPrefabStageChanging(PrefabStage stage) => Stop();

        private void OnPlayModeChanged(PlayModeStateChange change) => Stop();

        // Before Unity asks whether to save.
        private bool OnWantsToQuit()
        {
            Stop();
            return true;
        }
    }
}
