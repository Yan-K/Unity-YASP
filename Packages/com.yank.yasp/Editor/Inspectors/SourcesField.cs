using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor
{
    // The sources of one or more constraints. A ListView can't show them, as they aren't all in one list.
    internal sealed class SourcesField : Foldout
    {
        // Of the parts of a row, in points.
        private const float kHandleWidth = 14f;
        private const float kWeightWidth = 50f;
        private const float kButtonWidth = 24f;

        private readonly SerializedObject _object;
        private readonly YaspConstraint[] _constraints;
        private readonly VisualElement _rows = new VisualElement();
        private readonly ObjectField _newSource;
        private List<string> _shown = new List<string>();

        // What was chosen for a new source in the object picker that is still open. The picker tells every object that is clicked in it, so
        // the next one replaces it.
        private Transform _picked;

        public SourcesField(SerializedObject serializedObject, YaspConstraint[] constraints)
        {
            _object = serializedObject;
            _constraints = constraints;

            // Bound as a whole, so that the title shows prefab overrides and can revert added and removed sources. Unity remembers
            // then whether it is open. It starts closed, but this is the first thing anyone needs.
            SerializedProperty sources = serializedObject.FindProperty("sources");
            string opened = "YanK.Yasp.SourcesOpened." + constraints[0].GetType().Name;
            if (!SessionState.GetBool(opened, false))
            {
                sources.isExpanded = true;
                SessionState.SetBool(opened, true);
            }
            text = UiText.Sources;
            value = sources.isExpanded;
            bindingPath = sources.propertyPath;
            Section.MakeTitleBold(this);
            // The binding is there by then.
            RegisterCallback<GeometryChangedEvent>(_ => ShowArrow());

            Add(_rows);

            // An empty field to drop the next source on, in line with the others. There is always one.
            _newSource = new ObjectField
            {
                name = "new-source", objectType = typeof(Transform), allowSceneObjects = AllowsSceneObjects, tooltip = UiText.AddSource,
                style = { marginLeft = kHandleWidth + 3f, flexGrow = 1f, flexShrink = 1f, flexBasis = 0f }
            };
            _newSource.RegisterValueChangedCallback(change =>
            {
                change.StopPropagation();
                if (change.newValue is Transform source) AddSource(source);
            });
            // Whatever is dropped on it or opens the picker starts another source.
            _newSource.RegisterCallback<PointerDownEvent>(_ => _picked = null, TrickleDown.TrickleDown);
            _newSource.RegisterCallback<KeyDownEvent>(_ => _picked = null, TrickleDown.TrickleDown);
            _newSource.RegisterCallback<DragPerformEvent>(_ => _picked = null, TrickleDown.TrickleDown);
            // As much room as the weight takes in the other rows.
            var gap = new FloatField { style = { width = kWeightWidth, flexShrink = 0f, visibility = Visibility.Hidden } };
            gap.SetEnabled(false);
            var last = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            last.Add(_newSource);
            last.Add(gap);
            last.Add(new Button(() => Edit(UiText.AddSource, SourceEdits.Add))
            {
                name = "add", text = "+", tooltip = UiText.AddEmptySource, style = { width = kButtonWidth, flexShrink = 0f }
            });
            Add(last);
        }

        private bool AllowsSceneObjects => !EditorUtility.IsPersistent(_object.targetObject);

        private void AddSource(Transform source)
        {
            Transform picked = _picked;
            _picked = source;
            _newSource.SetValueWithoutNotify(null);
            Edit(UiText.AddSource, sources =>
            {
                int last = SourceEdits.Count(sources) - 1;
                if (picked == null || last < 0 || SourceEdits.ObjectOf(sources, last).objectReferenceValue != picked)
                {
                    SourceEdits.Add(sources);
                    last++;
                }
                SourceEdits.ObjectOf(sources, last).objectReferenceValue = source;
            });
        }

        // Only makes new rows when there are more or fewer than before: their fields update themselves. With several objects, only the
        // sources that all of them have.
        public void Update()
        {
            schedule.Execute(ShowArrow);
            int count = _constraints.Min(constraint => constraint == null ? 0 : constraint.SourceCount);

            SerializedProperty sources = _object.FindProperty("sources");
            var paths = new List<string>(count);
            for (int i = 0; i < count; i++) paths.Add(SourceEdits.Item(sources, i).propertyPath);
            if (paths.SequenceEqual(_shown)) return;
            _shown = paths;
            // Not now, as Unity can be in the middle of updating the old rows.
            if (panel != null) schedule.Execute(ShowRows);
            else ShowRows();
        }

        // Unity shows the arrow of a closed one as soon as the selected objects have different sources, also while it is open.
        private void ShowArrow()
        {
            Toggle title = this.Q<Toggle>(className: toggleUssClassName);
            if (title.showMixedValue) title.showMixedValue = false;
        }

        private void ShowRows()
        {
            _rows.Clear();
            for (int i = 0; i < _shown.Count; i++)
            {
                // It can be gone again by now. Then another update is on its way.
                SerializedProperty source = _object.FindProperty(_shown[i]);
                if (source != null) _rows.Add(CreateRow(source, i));
            }
            // The Inspector only binds what is there when it opens.
            if (panel != null) _rows.Bind(_object);
        }

        private VisualElement CreateRow(SerializedProperty source, int index)
        {
            var row = new VisualElement();
            var line = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            row.Add(line);
            // Looks like the one of Unity's own lists.
            var handle = new Label("=") { name = "drag", style = { width = kHandleWidth, flexShrink = 0f, unityTextAlign = TextAnchor.MiddleLeft } };
            handle.AddManipulator(new RowDrag(row, Move));
            line.Add(handle);
            line.Add(new ObjectField
            {
                objectType = typeof(Transform),
                allowSceneObjects = AllowsSceneObjects,
                bindingPath = source.FindPropertyRelative("transform").propertyPath,
                style = { flexGrow = 1f, flexShrink = 1f, flexBasis = 0f }
            });
            line.Add(new FloatField
            {
                bindingPath = source.FindPropertyRelative("weight").propertyPath,
                tooltip = UiText.SourceWeight,
                style = { width = kWeightWidth, flexShrink = 0f }
            });
            line.Add(new Button(() => Edit(UiText.RemoveSource, sources => SourceEdits.RemoveAt(sources, index)))
            {
                name = "remove", text = "−", tooltip = UiText.RemoveSource, style = { width = kButtonWidth, flexShrink = 0f }
            });
            if (!(_constraints[0] is YaspParentConstraint)) return row;

            row.style.marginBottom = 6f;
            row.Add(Fields.Create(source.FindPropertyRelative("positionOffset")));
            row.Add(Fields.Create(source.FindPropertyRelative("rotationOffsetDegrees")));
            return row;
        }

        private void Move(int from, int to)
        {
            Edit(UiText.MoveSource, sources => SourceEdits.Move(sources, from, to));
            // Otherwise the fields show the old order for a moment.
            _rows.Bind(_object);
        }

        // Every object on its own, because they can have different numbers of sources.
        private void Edit(string name, Action<SerializedProperty> edit)
        {
            Undo.IncrementCurrentGroup();
            foreach (Object target in _object.targetObjects)
            {
                using var single = new SerializedObject(target);
                edit(single.FindProperty("sources"));
                single.ApplyModifiedProperties();
            }
            Undo.SetCurrentGroupName(name);
            _object.Update();
            Update();
        }
    }
}
