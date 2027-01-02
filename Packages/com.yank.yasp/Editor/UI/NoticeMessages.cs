using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace YanK.Yasp.Editor
{
    // One thing that the notice says, in one line.
    internal sealed class NoticeMessage
    {
        // Who says it. Each says one thing at a time.
        public object Owner;

        // The page that it is shown with. Null: with every page.
        public object Page;

        // Tooltip: the whole of it, for the mouse on the line. Null: the text says it all.
        public string Text, Tooltip;

        public bool IsProblem;

        // With ⚠ before the text. Hints always have it.
        public bool HasIcon;

        // About what is selected now, or as important. Shown before the others, which come back when this one is gone.
        public bool IsAboutSelection;

        // The text of its button, null for none, and what the button does after it has closed the notice.
        public string Action, ActionTooltip;
        public Action Go;

        // What the button opens instead. That leaves the notice as it is.
        public Func<GenericMenu> Menu;

        // Problems that the line is about. It has the short text of the first one, with its first button, and opens to show all of
        // them with all of their buttons. AfterFix: called after one of the buttons.
        public IReadOnlyList<SetupHint> Hints;
        public Action AfterFix;

        // Closed by the user, and opened to show all of the hints.
        public bool IsClosed, IsOpen;

        // hints: at least one.
        public static NoticeMessage About(object owner, object page, IReadOnlyList<SetupHint> hints, Action afterFix)
        {
            SetupFix fix = hints[0].Fixes.FirstOrDefault();
            return new NoticeMessage
            {
                Owner = owner, Page = page, IsProblem = true, IsAboutSelection = true, Hints = hints, AfterFix = afterFix,
                Text = hints[0].Short ?? hints[0].Text, Tooltip = string.Join("\n", hints.Select(hint => hint.Text)),
                Action = fix?.Name, ActionTooltip = fix?.Tooltip
            };
        }

        // How many hints the line has no text of.
        public int More => Hints != null ? Hints.Count - 1 : 0;

        // Everything that it says.
        public IEnumerable<string> Says => Hints != null ? Hints.Select(hint => hint.Text) : new[] { Text };

        // A button of a hint, by the text of the hint and its own. Null: it isn't there any more.
        public SetupFix FindFix(string text, string name) => Hints?.FirstOrDefault(hint => hint.Text == text)?.Fixes.Find(fix => fix.Name == name);
    }

    // What there is to say, and which of it the notice shows.
    internal sealed class NoticeMessages
    {
        // The oldest first.
        private readonly List<NoticeMessage> _messages = new List<NoticeMessage>();

        // The newest one for this page or for every page, but one about the selection before all others. Null: nothing.
        public NoticeMessage On(object page) => _messages.Where(message => !message.IsClosed && (message.Page == null || message.Page == page))
            .OrderBy(message => message.IsAboutSelection).LastOrDefault();

        // Replaces what its owner said before. Without anything new in it, it stays closed when the user has closed it.
        public void Say(NoticeMessage message)
        {
            int index = _messages.FindIndex(other => other.Owner == message.Owner);
            if (index < 0)
            {
                _messages.Add(message);
                return;
            }
            NoticeMessage before = _messages[index];
            message.IsClosed = before.IsClosed && message.Says.All(before.Says.Contains);
            message.IsOpen = before.IsOpen && message.Hints != null;
            if (message.Says.SequenceEqual(before.Says))
            {
                _messages[index] = message;
                return;
            }
            _messages.RemoveAt(index);
            _messages.Add(message);
        }

        // Takes back what owner said. Whether there was anything.
        public bool Hush(object owner) => _messages.RemoveAll(message => message.Owner == owner) > 0;

        // Only the lines, without what was opened.
        public void Fold()
        {
            foreach (NoticeMessage message in _messages) message.IsOpen = false;
        }
    }
}
