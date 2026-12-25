using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor
{
    // The top row of an Inspector: one line about the problems of the setup, and buttons such as Preview at its end. The row is always
    // there and always as high, so that no field moves when a problem comes or goes while a value is changed. The line has the short
    // text of the first problem and how many more there are. The mouse on it shows all of them in full, and a click lists them below
    // the row, with what can be clicked for them. Only that click moves the fields.
    internal sealed class SetupHints : VisualElement
    {
        // Looking at a whole character takes too long to do it all the time while a slider is moved.
        private const long kDelayMilliseconds = 300;

        private const int kMostLinks = 8;

        private readonly SetupHint[] _always;
        private readonly Func<List<SetupHint>> _find;
        private readonly Button _line;
        private readonly Label _short, _more;
        private readonly YaspIcon _opens, _closes;
        private readonly VisualElement _list;
        private readonly List<SetupHint> _shown = new List<SetupHint>();
        private IVisualElementScheduledItem _check;

        // always: shown also when setup hints are switched off, such as that a newer version saved it. find: what is looked for again
        // after every change, or null.
        public SetupHints(IEnumerable<SetupHint> always, Func<List<SetupHint>> find, params VisualElement[] buttons)
        {
            _always = always.ToArray();
            _find = find;
            AddToClassList("yasp-hints");

            _line = new Button(() => IsOpen = !IsOpen) { name = "hints" };
            _line.AddToClassList("yasp-hints__line");
            _line.Add(new YaspIcon(YaspIcon.Warning, 13f));
            _short = YaspUI.Text(null, "yasp-hints__short");
            _line.Add(_short);
            _more = YaspUI.Text(null, "yasp-hints__more");
            _line.Add(_more);
            _line.Add(YaspUI.Space());
            _opens = new YaspIcon(YaspIcon.Down, 9f);
            _closes = new YaspIcon(YaspIcon.Up, 9f);
            _line.Add(_opens);
            _line.Add(_closes);

            VisualElement row = YaspUI.Box("yasp-hints__row", _line);
            foreach (VisualElement button in buttons) row.Add(button);
            Add(row);
            _list = YaspUI.Box("yasp-hints__list");
            Add(_list);
            IsOpen = false;

            Check();
            if (_find == null) return;
            RegisterCallback<AttachToPanelEvent>(_ => ObjectChangeEvents.changesPublished += CheckSoon);
            RegisterCallback<DetachFromPanelEvent>(_ => ObjectChangeEvents.changesPublished -= CheckSoon);
        }

        // Into the title row of a section, right of its title, for an Inspector that has no buttons for a top row. The list comes
        // below the title, also when the section is closed. A click on the line opens the list, not the section.
        internal void PutIn(Foldout section)
        {
            AddToClassList("yasp-hints--in-title");
            section.AddToClassList("yasp-section--hints");
            Toggle title = section.Q<Toggle>(className: Foldout.toggleUssClassName);
            title.Q(className: Toggle.inputUssClassName).Add(this);
            section.hierarchy.Insert(section.hierarchy.IndexOf(title) + 1, _list);
            _line.RegisterCallback<PointerDownEvent>(StopPropagation);
            _line.RegisterCallback<PointerUpEvent>(StopPropagation);
            _line.RegisterCallback<MouseDownEvent>(StopPropagation);
            _line.RegisterCallback<MouseUpEvent>(StopPropagation);
            _line.RegisterCallback<ClickEvent>(StopPropagation);
        }

        private static void StopPropagation(EventBase sent) => sent.StopPropagation();

        // The full texts of the hints that are shown, in their order.
        internal IEnumerable<string> Texts => _shown.Select(hint => hint.Text);

        internal Button Line => _line;

        internal string ShortText => _short.text;

        internal string MoreText => YaspUI.IsShown(_more) ? _more.text : "";

        // Whether all hints are listed in full below the row. What a click on the line changes.
        internal bool IsOpen
        {
            get => YaspUI.IsShown(_list);
            set
            {
                YaspUI.Show(_list, value);
                YaspUI.Show(_opens, !value);
                YaspUI.Show(_closes, value);
            }
        }

        // Any object of the character can matter, so every change counts.
        private void CheckSoon(ref ObjectChangeEventStream changes)
        {
            _check ??= schedule.Execute(Check);
            _check.ExecuteLater(kDelayMilliseconds);
        }

        // Looks again now, instead of a moment after a change.
        internal void Check()
        {
            _shown.Clear();
            _shown.AddRange(_always);
            if (_find != null && UserOptions.ShowSetupHints)
                foreach (SetupHint hint in _find())
                    if (_shown.All(other => other.Text != hint.Text)) _shown.Add(hint);

            _list.Clear();
            bool hasAny = _shown.Count > 0;
            // Hidden, but still as high.
            YaspUI.Keep(_line, hasAny);
            if (!hasAny)
            {
                // The next hint shouldn't push the fields down.
                IsOpen = false;
                _line.tooltip = null;
                return;
            }
            _short.text = _shown[0].Short ?? _shown[0].Text;
            _more.text = $"+{_shown.Count - 1}";
            YaspUI.Show(_more, _shown.Count > 1);
            _line.tooltip = string.Join("\n", Texts);
            foreach (SetupHint hint in _shown) _list.Add(Item(hint, fix => fix.Apply()));
        }

        // One hint in full, with its buttons and what it is about. apply: what its buttons do.
        internal static VisualElement Item(SetupHint hint, Action<SetupFix> apply)
        {
            var text = new Label(hint.Text);
            text.AddToClassList("yasp-hints__text");
            VisualElement item = YaspUI.Box("yasp-hints__item", YaspUI.Box("yasp-hints__say", new YaspIcon(YaspIcon.Warning, 13f), text));
            // Some can have been deleted since.
            List<Object> about = hint.Links.Where(link => link != null).ToList();
            if (about.Count + hint.Fixes.Count == 0) return item;

            VisualElement links = YaspUI.Box("yasp-hints__links");
            foreach (SetupFix fix in hint.Fixes)
                links.Add(new Button(() => apply(fix)) { text = fix.Name, tooltip = fix.Tooltip });
            foreach (Object link in about.Take(kMostLinks))
                links.Add(new Button(() => EditorGUIUtility.PingObject(link)) { text = UiText.Link(link) });
            if (about.Count > kMostLinks) links.Add(new Label($"+{about.Count - kMostLinks}"));
            item.Add(links);
            return item;
        }
    }
}
