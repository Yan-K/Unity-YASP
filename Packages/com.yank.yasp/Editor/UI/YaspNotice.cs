using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor
{
    // The line on the lower end of the pages that tells the user something, with a button for it and × to close it. It lies over the
    // page, so nothing moves when it comes and goes. Problems open upward, over the lower half of the page at most: all of them in
    // full, with all of their buttons. Taken from Yan-K Avatar Toolbox (MIT); here every page has its own, and problems.
    internal sealed class YaspNotice : VisualElement
    {
        private readonly NoticeMessages _messages = new NoticeMessages();
        private readonly HashSet<object> _pages = new HashSet<object>();
        private readonly ScrollView _details;
        private readonly VisualElement _say;
        private readonly YaspIcon _warning;
        private readonly Label _text, _more;
        private readonly Button _button, _opener, _opens, _closes;
        // What the details were built from.
        private List<object> _built = new List<object>();
        private object _page;
        private NoticeMessage _shown;

        // Called when it comes or goes, so the page can make room for it.
        public event Action<bool> Changed;

        public YaspNotice()
        {
            AddToClassList("yasp-notice");
            // It is as high as the details can get. Only what can be seen of it takes clicks.
            pickingMode = PickingMode.Ignore;
            _details = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            _details.AddToClassList("yasp-notice__details");

            _warning = new YaspIcon(YaspIcon.Warning);
            _text = YaspUI.Text(null, "yasp-notice__text");
            _more = YaspUI.Text(null, "yasp-notice__more");
            _say = YaspUI.Box("yasp-notice__say", _warning, _text, _more);
            _say.AddManipulator(new Clickable(() => IsOpen = !IsOpen));
            _button = YaspUI.Button(null, string.Empty, Click);
            _opener = YaspUI.Opener(string.Empty, () => _shown?.Menu?.Invoke());
            _opens = YaspUI.Flat(YaspIcon.Up, () => IsOpen = true, UiText.ShowInFull, 11f);
            _closes = YaspUI.Flat(YaspIcon.Down, () => IsOpen = false, UiText.ShowLess, 11f);
            VisualElement line = YaspUI.Box("yasp-notice__line", _say, _button, _opener, _opens, _closes, YaspUI.Flat(YaspIcon.Close, Close, UiText.CloseTooltip, 11f));
            Add(YaspUI.Box("yasp-notice__box", _details, line));
            YaspUI.Show(this, false);
        }

        // What is shown now, null when nothing. Of problems, the short text of the first one.
        public string Text => _shown?.Text;

        public bool IsProblem => _shown != null && _shown.IsProblem;

        // The text of the button, null when there is none.
        public string Action => _shown?.Action;

        // The problems that are shown, null when it is about something else.
        public IReadOnlyList<SetupHint> Hints => _shown?.Hints;

        // The button that is shown, for the tests.
        internal Button Button => _shown?.Menu != null ? _opener : _button;

        internal ScrollView Details => _details;

        // Whether all problems are shown in full, above the line. What a click on the line or on ⌃ changes.
        public bool IsOpen
        {
            get => _shown != null && _shown.IsOpen;
            set
            {
                if (_shown == null || _shown.Hints == null) return;
                _shown.IsOpen = value;
                Refresh();
            }
        }

        // A page, whose messages are only shown with it. Owners that aren't pages say something on every page.
        public void AddPage(object page) => _pages.Add(page);

        // The page that is shown. Messages of other pages wait until theirs is shown again.
        public object Page
        {
            get => _page;
            set
            {
                _page = value;
                _messages.Fold();
                Refresh();
            }
        }

        // Says something for owner. The same text again changes nothing, so it can be called on every refresh, and a text that the user
        // closed stays closed until another one comes. action: the text of the button, null for none. go: what the button does after
        // the notice is closed. Null or empty text takes back what owner said.
        public void Say(object owner, string text, bool isProblem = false, string action = null, Action go = null)
        {
            if (string.IsNullOrEmpty(text)) Hush(owner);
            else Say(new NoticeMessage { Owner = owner, Page = _pages.Contains(owner) ? owner : null, Text = text, IsProblem = isProblem, Action = action, Go = go });
        }

        public void Say(NoticeMessage message)
        {
            _messages.Say(message);
            Refresh();
        }

        // Takes back what owner said.
        public void Hush(object owner)
        {
            if (_messages.Hush(owner)) Refresh();
        }

        // What × does. What else there is to say is shown then.
        public void Close()
        {
            if (_shown == null) return;
            _shown.IsClosed = true;
            Refresh();
        }

        // What the button does. For a problem, what its button does: the notice goes when the problem is gone. Otherwise it closes the
        // notice, then does what it says.
        public void Click()
        {
            NoticeMessage message = _shown;
            if (message == null || message.Action == null || message.Menu != null) return;
            if (message.Hints != null)
            {
                Fix(message.Hints[0].Text, message.Action);
                return;
            }
            message.IsClosed = true;
            Refresh();
            message.Go?.Invoke();
        }

        // The problems can have been found again since the button was built.
        private void Fix(string text, string name)
        {
            NoticeMessage message = _shown;
            SetupFix fix = message?.FindFix(text, name);
            if (fix == null) return;
            fix.Apply();
            message.AfterFix?.Invoke();
        }

        private void Refresh()
        {
            NoticeMessage shown = _messages.On(_page);
            bool changed = (shown == null) != (_shown == null);
            _shown = shown;
            YaspUI.Show(this, shown != null);
            ShowDetails();
            if (shown != null)
            {
                bool hasHints = shown.Hints != null;
                EnableInClassList("yasp-notice--problem", shown.IsProblem);
                EnableInClassList("yasp-notice--hints", hasHints);
                YaspUI.Show(_warning, hasHints || shown.HasIcon);
                _text.text = shown.Text;
                _say.tooltip = shown.Tooltip ?? shown.Text;
                _more.text = $"+{shown.More}";
                YaspUI.Show(_more, shown.More > 0);
                YaspUI.Show(_button, shown.Action != null && shown.Menu == null);
                YaspUI.SetText(_button, shown.Action ?? string.Empty);
                _button.tooltip = shown.ActionTooltip;
                YaspUI.Show(_opener, shown.Menu != null);
                YaspUI.SetText(_opener, shown.Action ?? string.Empty);
                _opener.tooltip = shown.ActionTooltip;
                YaspUI.Show(_opens, hasHints && !shown.IsOpen);
                YaspUI.Show(_closes, hasHints && shown.IsOpen);
                BringToFront();
            }
            if (changed) Changed?.Invoke(shown != null);
        }

        // Built again only when something in them is different, so that a click there isn't stopped by a refresh.
        private void ShowDetails()
        {
            YaspUI.Show(_details, IsOpen);
            var parts = new List<object>();
            if (IsOpen)
                foreach (SetupHint hint in _shown.Hints)
                {
                    parts.Add(hint.Text);
                    foreach (SetupFix fix in hint.Fixes) parts.Add(fix.Name);
                    foreach (Object link in hint.Links.Where(link => link != null))
                    {
                        parts.Add(link);
                        parts.Add(UiText.Link(link));
                    }
                }
            if (parts.SequenceEqual(_built)) return;
            _built = parts;
            _details.Clear();
            if (!IsOpen) return;
            foreach (SetupHint hint in _shown.Hints) _details.Add(SetupHints.Item(hint, fix => Fix(hint.Text, fix.Name)));
        }
    }
}
