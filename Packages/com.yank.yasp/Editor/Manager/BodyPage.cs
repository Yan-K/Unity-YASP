using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // The Body tab, which the menu Body Setup opens: gives the parts of the character colliders in one go. Everything it shows comes from
    // the scene. Only the choices that aren't in the scene are kept in BodySetupMemory.
    internal sealed class BodyPage : YaspPage
    {
        private readonly VisualElement _empty, _content, _messages;
        private readonly YaspField _bodyMesh;
        private readonly YaspFold _bonesFold;
        private readonly Toggle _guess, _all, _show;
        private readonly YaspField[] _boneFields = new YaspField[BodyParts.Count];
        private readonly RowView[] _rowViews = new RowView[BodyParts.Count];
        private readonly Button _resetAll, _place;

        private BodyBones _bones;
        private List<PartRow> _rows = new List<PartRow>();
        private List<(SkinnedMeshRenderer Renderer, SkinSample Sample)> _samples = new List<(SkinnedMeshRenderer, SkinSample)>();
        private List<object> _readFor;
        private SkinnedMeshRenderer _body;
        private Transform _bonesOpenedFor;
        private readonly LineBuffer _lines = new LineBuffer();

        public BodyPage(YaspManager window) : base(window)
        {
            _empty = YaspUI.Empty(UiText.NoRootObject);
            Add(_empty);
            _content = new VisualElement();
            Add(_content);

            _bodyMesh = new YaspField(typeof(SkinnedMeshRenderer), true, UiText.None, picked =>
            {
                // Choosing the one that is used anyway changes nothing.
                var chosen = picked as SkinnedMeshRenderer;
                Choices.BodyMesh = chosen == _body && Choices.BodyMesh == null ? null : chosen;
                _readFor = null;
                Refresh();
            }) { tooltip = UiText.BodyMeshTooltip };
            VisualElement bodyMesh = YaspUI.Block(YaspUI.Row(UiText.BodyMesh, _bodyMesh));
            YaspUI.NoDrop(bodyMesh);
            _content.Add(bodyMesh);

            _bonesFold = new YaspFold(UiText.Bones, null, false);
            YaspUI.NoDrop(_bonesFold);
            _guess = new Toggle { value = BodySetupOptions.GuessBones, tooltip = UiText.GuessBonesTooltip };
            _guess.RegisterValueChangedCallback(change =>
            {
                BodySetupOptions.GuessBones = change.newValue;
                _readFor = null;
                Refresh();
            });
            _bonesFold.Add(YaspUI.Row(UiText.GuessBones, _guess));
            foreach (BodyPart part in BodyParts.All)
            {
                var field = new YaspField(typeof(Transform), true, UiText.None, picked =>
                {
                    Choices.Bones[(int)part] = picked as Transform;
                    _readFor = null;
                    Refresh();
                });
                _boneFields[(int)part] = field;
                _bonesFold.Add(YaspUI.Row(UiText.Name(part), field));
            }
            _content.Add(_bonesFold);

            _messages = YaspUI.Block();
            _messages.AddToClassList("yasp-messages");
            _content.Add(_messages);

            // The titles of the columns, then a line for each part.
            var list = YaspUI.Block();
            _content.Add(list);
            var header = YaspUI.Box("yasp-part__line");
            _all = YaspUI.EndWithDots(new Toggle { text = UiText.AllParts });
            _all.AddToClassList("yasp-part__name");
            _all.RegisterValueChangedCallback(change =>
            {
                foreach (PartRow row in _rows) Choices.Wanted[(int)row.Part] = change.newValue ? Choice.On : Choice.Off;
                Refresh();
            });
            header.Add(_all);
            Label global = YaspUI.Text(UiText.Global, "yasp-part__global");
            global.tooltip = UiText.GlobalTooltip;
            header.Add(global);
            list.Add(header);
            foreach (BodyPart part in BodyParts.All)
            {
                var row = new RowView(this, part);
                _rowViews[(int)part] = row;
                list.Add(row);
            }

            // In the foot of the window, where they can always be reached. Not named Show in Scene View, which the preview above it has.
            _show = YaspUI.EndWithDots(YaspUI.Check(UiText.ShowShapes, BodySetupOptions.ShowShapes, isOn =>
            {
                BodySetupOptions.ShowShapes = isOn;
                SceneView.RepaintAll();
            }, UiText.ShowShapesTooltip));
            _resetAll = YaspUI.Button(null, UiText.ResetAll, () =>
            {
                BodySetupActions.Reset(_rows);
                Refresh();
            }, UiText.ResetAllTooltip);
            _place = YaspUI.Primary(UiText.Place, () =>
            {
                BodySetupActions.Apply(_rows);
                Refresh();
            });
            Foot.Add(_show);
            Foot.Add(YaspUI.Space());
            Foot.Add(_resetAll);
            Foot.Add(_place);
        }

        public override string Title => UiText.Body;

        private BodySetupChoices Choices => BodySetupMemory.instance.For(RootObject);

        // For the tests.
        internal IReadOnlyList<PartRow> Rows => _rows;

        internal Button PlaceButton => _place;

        internal VisualElement EmptyText => _empty;

        public override void RootObjectChanged()
        {
            base.RootObjectChanged();
            _readFor = null;
        }

        public override void Leave() => SceneView.RepaintAll();

        // Reads the root object again and shows what is there now.
        public override void Refresh()
        {
            BodySetupChoices choices = Choices;
            BodyShape[] shapes = null;
            int body = -1;
            // Place and Reset write these sizes and places into the scene, so they must not come from a pose of the preview.
            CharacterPreview.instance.WithOwnPoses(() =>
            {
                _bones = BodyBones.Find(RootObject, BodySetupOptions.GuessBones, choices.Bones);
                Read(choices);
                shapes = BodyMeasure.Measure(_bones, _samples.Select(s => s.Sample).ToList(), out body);
            });
            _body = choices.BodyMesh != null ? choices.BodyMesh : body >= 0 ? _samples[body].Renderer : null;
            _rows = PartRows.Build(_bones, shapes, CollidersOf(_bones), choices.Wanted, choices.Global);
            ShowRows();
            SayWhatIsUnused();
            SceneView.RepaintAll();
        }

        // The colliders that Place adds to the head, chest, hips and legs touch nothing before a chain has them in its list. Not said
        // while there is no chain that they could be added to.
        private void SayWhatIsUnused()
        {
            List<YaspCollider> unused = UserOptions.ShowSetupHints ? SetupCheck.FindUnused(PartRows.Staying(_rows)) : new List<YaspCollider>();
            if (unused.Count == 0 || ListScope.Around<YaspChain>(unused, RootObject, out _).Count == 0)
            {
                Hush();
                return;
            }
            Window.Notice.Say(new NoticeMessage
            {
                Owner = this, Page = this, Text = UiText.UnusedColliders(unused.Count), Tooltip = UiText.UnusedCollidersTooltip, IsProblem = true,
                Action = UiText.AddToChains, ActionTooltip = UiText.AddUnusedTooltip, Menu = () => ListScope.Menu(ChainChoices())
            });
        }

        // For the colliders that no chain has when the menu opens.
        internal List<MenuChoice> ChainChoices() => ColliderLists.ChainChoices(SetupCheck.FindUnused(PartRows.Staying(_rows)), RootObject, Refresh);

        // Only when the meshes or the bones are different. A mesh without weights is shown as it stands, so then also when the pose changes.
        private void Read(BodySetupChoices choices)
        {
            Transform root = RootObject;
            var now = new List<object> { root, choices.BodyMesh };
            for (int i = 0; i < BodyParts.Count; i++) now.Add(_bones[(BodyPart)i]);
            foreach (SkinnedMeshRenderer skin in SkinReader.Skins(root, choices.BodyMesh))
            {
                now.Add(skin);
                now.Add(skin.sharedMesh);
                Mesh mesh = skin.sharedMesh;
                if (mesh == null) continue;
                for (int i = 0; i < mesh.blendShapeCount; i++) now.Add(skin.GetBlendShapeWeight(i));
                if (!mesh.isReadable) now.Add(skin.transform.localToWorldMatrix);
            }
            if (_samples.Any(s => s.Sample.BindPoses == null))
                foreach (BodyPart part in BodyParts.All)
                    if (_bones[part] != null) now.Add(_bones[part].localToWorldMatrix);
            if (_readFor != null && _readFor.SequenceEqual(now)) return;
            _readFor = now;
            try
            {
                _samples = root != null && !EditorUtility.IsPersistent(root) ? SkinReader.Read(_bones, choices.BodyMesh) : new List<(SkinnedMeshRenderer, SkinSample)>();
            }
            catch (Exception e)
            {
                // The sizes come from the height then.
                Debug.LogException(e);
                _samples = new List<(SkinnedMeshRenderer, SkinSample)>();
            }
        }

        // Of the whole root object, and of bones that the user chose outside of it.
        private IEnumerable<YaspCollider> CollidersOf(BodyBones bones)
        {
            Transform root = RootObject;
            if (root == null) return Enumerable.Empty<YaspCollider>();
            IEnumerable<YaspCollider> all = root.GetComponentsInChildren<YaspCollider>(true);
            foreach (BodyPart part in BodyParts.All)
                if (bones[part] != null && !bones[part].IsChildOf(root)) all = all.Concat(bones[part].GetComponents<YaspCollider>());
            return all;
        }

        private void ShowRows()
        {
            Transform root = RootObject;
            bool hasRoot = root != null, inScene = hasRoot && !EditorUtility.IsPersistent(root) && root.gameObject.scene.IsValid();
            YaspUI.Show(_empty, !hasRoot);
            YaspUI.Show(_content, hasRoot);
            ShowFoot(hasRoot);

            _bodyMesh.SetValueWithoutNotify(_body);
            _guess.SetValueWithoutNotify(BodySetupOptions.GuessBones);
            foreach (BodyPart part in BodyParts.All) _boneFields[(int)part].SetValueWithoutNotify(_bones[part]);
            // Opens by itself once for each root object, when it lacks bones. The user can close it again.
            if (_bonesOpenedFor != root)
            {
                _bonesOpenedFor = root;
                _bonesFold.IsOpen = hasRoot && _rows.Any(row => row.IsMissingBone);
            }

            _messages.Clear();
            if (hasRoot && !inScene) _messages.Add(new HelpBox(UiText.NotInScene(root.name), HelpBoxMessageType.Warning));
            if (inScene && _rows.Any(row => row.Shape.IsValid) && !_rows.Any(row => row.Shape.IsMeasured))
                _messages.Add(new HelpBox(UiText.NoMesh, HelpBoxMessageType.Info));
            int chains = ChainsListing(_rows.Where(row => row.IsToRemove).Select(row => row.Collider).ToList());
            if (chains > 0) _messages.Add(new HelpBox(UiText.StaysInLists(chains), HelpBoxMessageType.Warning));
            YaspUI.Show(_messages, _messages.childCount > 0);

            int wanted = _rows.Count(row => row.IsWanted);
            _all.showMixedValue = wanted > 0 && wanted < _rows.Count;
            _all.SetValueWithoutNotify(wanted == _rows.Count);
            foreach (PartRow row in _rows) _rowViews[(int)row.Part].Show(row, inScene);

            bool places = inScene && _rows.Any(row => row.IsToPlace), removes = inScene && _rows.Any(row => row.IsToRemove);
            YaspUI.SetText(_place, places && removes ? UiText.PlaceAndRemove : removes ? UiText.Remove : UiText.Place);
            _place.SetEnabled(places || removes);
            _resetAll.SetEnabled(inScene && _rows.Any(row => row.CanReset));
        }

        // Also chains that are switched off, such as those of clothes that the character doesn't wear now.
        private static int ChainsListing(List<YaspCollider> removed)
        {
            if (removed.Count == 0) return 0;
            var chains = new List<YaspChain>();
            ListScope.FindInScene(chains);
            return chains.Count(chain => chain.Colliders.Any(collider => collider != null && removed.Contains(collider)));
        }

        public override void OnSceneGUI(SceneView view)
        {
            if (!BodySetupOptions.ShowShapes || Event.current.type != EventType.Repaint || RootObject == null) return;
            var viewpoint = Viewpoint.Of(view.camera);
            foreach (PartRow row in _rows.Where(row => row.IsToPlace)) BodySetupPainter.AddShape(_lines, row.Bone, row.Shape, viewpoint);
            Draw(Palette.Collider, viewpoint);
            // The ones that are there already draw themselves while they are selected, so these are fainter.
            foreach (PartRow row in _rows.Where(row => row.Collider != null && row.IsWanted)) AddCollider(row.Collider, viewpoint);
            Draw(Palette.Faded(Palette.Collider), viewpoint);
            foreach (PartRow row in _rows.Where(row => row.IsToRemove)) AddCollider(row.Collider, viewpoint);
            Draw(Palette.Faded(Palette.Excluded), viewpoint);
        }

        private void AddCollider(YaspCollider collider, in Viewpoint view)
        {
            if (collider != null && collider.Subject != null && !collider.IsFromNewerVersion) ColliderPainter.AddOutline(_lines, collider, view);
        }

        // Like the gizmos of the components, with dark copies next to the lines.
        private void Draw(Color color, in Viewpoint view)
        {
            if (_lines.IsEmpty) return;
            Vector3[] points = _lines.Points.ToArray();
            _lines.Clear();
            CompareFunction test = Handles.zTest;
            Handles.zTest = CompareFunction.Always;
            Color shadow = Palette.Shadow;
            shadow.a *= color.a;
            using (new Handles.DrawingScope(shadow, view.Shift(1f, 0f))) Handles.DrawLines(points);
            using (new Handles.DrawingScope(shadow, view.Shift(0f, -1f))) Handles.DrawLines(points);
            using (new Handles.DrawingScope(color)) Handles.DrawLines(points);
            Handles.zTest = test;
        }

        // Selects the collider and shows it from close by.
        internal static void Locate(YaspCollider collider)
        {
            if (collider == null) return;
            Selection.activeGameObject = collider.gameObject;
            EditorGUIUtility.PingObject(collider.gameObject);
            if (collider.Subject == null || SceneView.lastActiveSceneView == null) return;
            PlacedFrame frame = ColliderPainter.FrameOf(collider);
            float size = Mathf.Max(collider.Radius, collider.Height) * frame.Scale * 3f;
            SceneView.lastActiveSceneView.Frame(new Bounds(frame.Position, Vector3.one * size), false);
        }

        // One part: whether it is wanted, what it has, and the buttons for it. Hidden controls keep their space, so the columns stay in line.
        private sealed class RowView : VisualElement
        {
            private readonly BodyPage _page;
            private readonly BodyPart _part;
            private readonly Toggle _check, _global;
            private readonly Label _state, _problem;
            private readonly Button _select, _reset;
            private PartRow _row;

            public RowView(BodyPage page, BodyPart part)
            {
                _page = page;
                _part = part;
                AddToClassList("yasp-part");
                VisualElement line = YaspUI.Box("yasp-part__line");
                Add(line);
                _check = YaspUI.EndWithDots(new Toggle { text = UiText.Name(part) });
                _check.AddToClassList("yasp-part__name");
                _check.RegisterValueChangedCallback(change =>
                {
                    _page.Choices.Wanted[(int)_part] = change.newValue ? Choice.On : Choice.Off;
                    _page.Refresh();
                });
                line.Add(_check);
                _state = YaspUI.Text(null, "yasp-part__state");
                _state.AddToClassList("yasp-dim");
                line.Add(_state);
                _select = YaspUI.Button(null, UiText.Select, () => Locate(_row?.Collider), UiText.SelectTooltip);
                line.Add(_select);
                _reset = YaspUI.Button(null, UiText.Reset, () =>
                {
                    BodySetupActions.Reset(new[] { _row });
                    _page.Refresh();
                }, UiText.ResetTooltip);
                line.Add(_reset);
                _global = new Toggle { tooltip = UiText.GlobalTooltip };
                _global.AddToClassList("yasp-part__global");
                _global.RegisterValueChangedCallback(change =>
                {
                    if (_row?.Collider != null) BodySetupActions.SetGlobal(_row, change.newValue);
                    else _page.Choices.Global[(int)_part] = change.newValue ? Choice.On : Choice.Off;
                    _page.Refresh();
                });
                line.Add(_global);
                _problem = YaspUI.Text(null, "yasp-part__problem");
                YaspUI.Show(_problem, false);
                Add(_problem);
            }

            public void Show(PartRow row, bool canChange)
            {
                _row = row;
                _check.SetValueWithoutNotify(row.IsWanted);
                _state.text = row.IsMissingBone ? UiText.NoBone : row.State == PartState.Placed ? UiText.Placed : row.State == PartState.Adjusted ? UiText.Adjusted : "";
                _state.tooltip = row.IsMissingBone ? UiText.NoBoneTooltip : row.State == PartState.Placed ? UiText.PlacedTooltip : row.State == PartState.Adjusted ? UiText.AdjustedTooltip : "";
                YaspUI.Keep(_select, row.Collider != null);
                YaspUI.Keep(_reset, row.CanReset);
                _reset.SetEnabled(canChange);
                _global.SetValueWithoutNotify(row.IsGlobal);
                _global.SetEnabled(canChange && (row.Collider == null || PartRow.CanChange(row.Collider)));
                bool hasProblem = row.IsWanted && row.HasNoLength;
                _problem.text = hasProblem ? UiText.NoLength(row.Bone.name) : "";
                YaspUI.Show(_problem, hasProblem);
            }
        }
    }
}
