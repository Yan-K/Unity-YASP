using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // Plays the measured and the simulated motion of a case on top of each other in the Scene view. Only for derive cases.
    internal sealed class ComparisonWindow : EditorWindow
    {
        private static readonly Color kMeasured = new Color(0.2f, 0.55f, 0.93f);
        private static readonly Color kSimulated = new Color(0.95f, 0.45f, 0.19f);

        [SerializeField] private string _id;
        [SerializeField] private bool _loop = true;
        [SerializeField] private bool _showMeasured = true;
        [SerializeField] private bool _showSimulated = true;

        private DataSet _data;
        private readonly List<string> _ids = new List<string>();
        private MeasuredCase _case;
        private Skeleton _skeleton;
        private Trajectory _simulated;
        private double[] _times;

        private bool _playing;
        private double _time;
        private double _clock;

        private ListView _list;
        private HelpBox _problem;
        private ToolbarToggle _playToggle;
        private ToolbarToggle _simulatedToggle;
        private ToolbarButton _frameButton;
        private SliderInt _slider;

        [MenuItem("Window/YASP/Compare with Measurement")]
        private static void Open() => GetWindow<ComparisonWindow>("Compare");

        private void OnEnable()
        {
            SceneView.duringSceneGui += DrawInScene;
            EditorApplication.update += Advance;
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= DrawInScene;
            EditorApplication.update -= Advance;
            SceneView.RepaintAll();
        }

        private void CreateGUI()
        {
            var search = new ToolbarSearchField { style = { flexGrow = 1, flexShrink = 1, width = StyleKeyword.Auto } };
            search.RegisterValueChangedCallback(change => Filter(change.newValue));
            var top = new Toolbar();
            top.Add(search);
            rootVisualElement.Add(top);

            _list = new ListView(_ids, 20, () => new Label { style = { unityTextAlign = TextAnchor.MiddleLeft, paddingLeft = 6 } }, (element, index) => ((Label)element).text = _ids[index])
            {
                selectionType = SelectionType.Single,
                style = { flexGrow = 1 }
            };
            _list.selectionChanged += selection => Select(selection.FirstOrDefault() as string);
            rootVisualElement.Add(_list);

            _problem = new HelpBox("", HelpBoxMessageType.Error);
            rootVisualElement.Add(_problem);

            _slider = new SliderInt { showInputField = true, style = { marginLeft = 6, marginRight = 6 } };
            _slider.RegisterValueChangedCallback(change => GoTo(change.newValue));
            rootVisualElement.Add(_slider);

            var bottom = new Toolbar();
            _playToggle = AddToggle(bottom, "Play", false, Play);
            AddToggle(bottom, "Loop", _loop, on => _loop = on);
            _frameButton = new ToolbarButton(Frame) { text = "Frame" };
            bottom.Add(_frameButton);
            bottom.Add(new ToolbarSpacer { style = { flexGrow = 1 } });
            Mark(AddToggle(bottom, "Measured", _showMeasured, on => _showMeasured = on), kMeasured);
            _simulatedToggle = AddToggle(bottom, "Simulated", _showSimulated, on => _showSimulated = on);
            Mark(_simulatedToggle, kSimulated);
            rootVisualElement.Add(bottom);

            OpenDataSet();
        }

        private static ToolbarToggle AddToggle(Toolbar bar, string text, bool value, Action<bool> changed)
        {
            var toggle = new ToolbarToggle { text = text, value = value };
            toggle.RegisterValueChangedCallback(change =>
            {
                changed(change.newValue);
                SceneView.RepaintAll();
            });
            bar.Add(toggle);
            return toggle;
        }

        // The toggles are the legend of the lines in the Scene view.
        private static void Mark(ToolbarToggle toggle, Color color)
        {
            toggle.style.borderBottomWidth = 3;
            toggle.style.borderBottomColor = color;
        }

        private void OpenDataSet()
        {
            string problem;
            try
            {
                string folder = AcceptanceTests.DataSetFolder(out problem);
                if (folder != null) _data = new DataSet(folder);
            }
            catch (Exception exception)
            {
                problem = exception.Message;
            }
            Filter("");
            if (problem == null && _ids.Contains(_id)) Select(_id);
            else Show(problem);
        }

        private void Filter(string text)
        {
            _ids.Clear();
            if (_data != null)
                _ids.AddRange(_data.Cases.Where(entry => entry.Set == CaseSet.Derive && entry.Id.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0).Select(entry => entry.Id));
            _list.RefreshItems();
            // The selection is an index, which now belongs to another case.
            _list.SetSelectionWithoutNotify(_ids.Contains(_id) ? new[] { _ids.IndexOf(_id) } : new int[0]);
        }

        private void Select(string id)
        {
            if (id == null) return;
            _id = id;
            _case = null;
            _simulated = null;
            string problem = null;
            try
            {
                MeasuredCase loaded = _data.Load(_data.Find(id));
                _skeleton = new Skeleton(loaded.Input);
                _times = loaded.Input.Times();
                _case = loaded;
                Trajectory simulated = CaseSolver.Create()?.Solve(loaded.Input);
                if (simulated != null && (simulated.Frames != loaded.Measured.Frames || simulated.Bones != loaded.Measured.Bones)) throw new DataSetException("the simulation returned the wrong number of poses");
                _simulated = simulated;
            }
            catch (Exception exception)
            {
                problem = exception.Message;
                if (!(exception is DataSetException)) Debug.LogException(exception);
            }
            Show(problem);
        }

        private void Show(string problem)
        {
            _problem.text = problem;
            _problem.style.display = problem == null ? DisplayStyle.None : DisplayStyle.Flex;
            bool loaded = _case != null;
            _slider.SetEnabled(loaded);
            _playToggle.SetEnabled(loaded);
            _frameButton.SetEnabled(loaded);
            _simulatedToggle.SetEnabled(_simulated != null);
            // Otherwise the new end could move the value, which would count as a change by the user.
            _slider.SetValueWithoutNotify(0);
            _slider.highValue = loaded ? _times.Length - 1 : 0;
            GoTo(loaded ? _case.CompareFrom : 0);
        }

        private void GoTo(int frame)
        {
            _slider.SetValueWithoutNotify(frame);
            _time = _case != null ? _times[frame] : 0;
            SceneView.RepaintAll();
        }

        private void Play(bool on)
        {
            _playing = on;
            _clock = EditorApplication.timeSinceStartup;
            // Pressing Play at the end starts over.
            if (on && _slider.value == _slider.highValue) GoTo(0);
        }

        private void Advance()
        {
            if (!_playing || _case == null) return;
            double now = EditorApplication.timeSinceStartup;
            _time += now - _clock;
            _clock = now;
            if (_time > _times[_times.Length - 1])
            {
                if (_loop) _time = _times[0];
                else _playToggle.value = false;
            }
            int frame = Array.BinarySearch(_times, _time);
            if (frame < 0) frame = math.clamp(~frame - 1, 0, _times.Length - 1);
            if (frame == _slider.value) return;
            _slider.SetValueWithoutNotify(frame);
            SceneView.RepaintAll();
        }

        private void Frame()
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) return;
            var bounds = new Bounds(_case.Measured[0, 0].pos, Vector3.zero);
            for (int frame = 0; frame < _case.Measured.Frames; frame++)
                for (int bone = 0; bone < _case.Measured.Bones; bone++) bounds.Encapsulate(_case.Measured[frame, bone].pos);
            view.Frame(bounds, false);
        }

        private void DrawInScene(SceneView view)
        {
            if (_case == null || Event.current.type != EventType.Repaint) return;
            if (_showMeasured) Draw(_case.Measured, kMeasured, 5);
            if (_showSimulated && _simulated != null) Draw(_simulated, kSimulated, 2.5f);
        }

        private void Draw(Trajectory poses, Color color, float width)
        {
            Handles.color = color;
            for (int bone = 0; bone < poses.Bones; bone++)
            {
                RigidTransform pose = poses[_slider.value, bone];
                int parent = _skeleton.Parent(_case.Input.ObservedNodes[bone], _slider.value);
                if (parent >= 0 && _skeleton.HasFixedParents(parent)) Handles.DrawAAPolyLine(width, _skeleton.Position(poses, _slider.value, parent), pose.pos);
                // Shows the twist, which the bones themselves don't.
                Handles.DrawAAPolyLine(width, pose.pos, pose.pos + math.rotate(pose.rot, Skeleton.Across(_skeleton.Axis[bone])) * (0.1f * _skeleton.Unit[bone]));
            }
        }
    }
}
