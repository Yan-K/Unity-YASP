using System.Linq;
using NUnit.Framework;

namespace YanK.Yasp.Editor.Tests.Manager
{
    // What the notice of YASP Manager shows when there are several things to say. Uses nothing that only exists in Unity itself, so
    // this also runs outside of it.
    public class NoticeMessagesTests
    {
        private readonly object _page = new object(), _other = new object(), _selected = new object();
        private NoticeMessages _messages;
        private int _refreshes;

        [SetUp]
        public void Create()
        {
            _messages = new NoticeMessages();
            _refreshes = 0;
        }

        // Closing the one about the selection brings the other one back, and so does fixing it.
        [Test]
        public void WhatIsAboutTheSelectionComesFirst([Values] bool isFirst)
        {
            if (isFirst) SayHints(Hint("No bone"));
            SayCount("3 problems");
            if (!isFirst) SayHints(Hint("No bone"));
            Assert.AreEqual("No bone", _messages.On(_page).Text);
            // Counted again.
            SayCount("2 problems");
            Assert.AreEqual("No bone", _messages.On(_page).Text);
            Assert.IsNull(_messages.On(_other));

            _messages.On(_page).IsClosed = true;
            Assert.AreEqual("2 problems", _messages.On(_page).Text);
            SayHints(Hint("Radius"));
            Assert.AreEqual("Radius", _messages.On(_page).Text);
            Assert.IsTrue(_messages.Hush(_selected));
            Assert.IsFalse(_messages.Hush(_selected));
            Assert.AreEqual("2 problems", _messages.On(_page).Text);
        }

        [Test]
        public void TheNewestIsShown()
        {
            SayCount("3 problems");
            _messages.Say(new NoticeMessage { Owner = this, Text = "Everywhere" });
            Assert.AreEqual("Everywhere", _messages.On(_page).Text);
            Assert.AreEqual("Everywhere", _messages.On(_other).Text);
            // The same again isn't newer.
            SayCount("3 problems");
            Assert.AreEqual("Everywhere", _messages.On(_page).Text);
            SayCount("4 problems");
            Assert.AreEqual("4 problems", _messages.On(_page).Text);
        }

        // Fixing one of them says nothing new, so it isn't there again. A problem that wasn't among them is.
        [Test]
        public void AClosedOneComesBackOnlyWithSomethingNew()
        {
            SayHints(Hint("No bone"), Hint("Radius"));
            _messages.On(_page).IsClosed = true;
            SayHints(Hint("No bone"), Hint("Radius"));
            Assert.IsNull(_messages.On(_page));
            SayHints(Hint("Radius"));
            Assert.IsNull(_messages.On(_page));
            SayHints(Hint("Radius"), Hint("Loop"));
            Assert.AreEqual("Radius", _messages.On(_page).Text);

            // Others are selected.
            _messages.On(_page).IsClosed = true;
            _messages.Hush(_selected);
            SayHints(Hint("Radius"));
            Assert.AreEqual("Radius", _messages.On(_page).Text);
        }

        // It stays open while the problems change, until it says something else or another page is shown.
        [Test]
        public void ItStaysOpenWhileProblemsAreFixed()
        {
            SayHints(Hint("No bone"), Hint("Radius"));
            Assert.IsFalse(_messages.On(_page).IsOpen);
            _messages.On(_page).IsOpen = true;
            SayHints(Hint("No bone"), Hint("Radius"));
            Assert.IsTrue(_messages.On(_page).IsOpen);
            SayHints(Hint("Radius"));
            Assert.IsTrue(_messages.On(_page).IsOpen);
            _messages.Fold();
            Assert.IsFalse(_messages.On(_page).IsOpen);
            _messages.On(_page).IsOpen = true;
            _messages.Hush(_selected);
            SayHints(Hint("Radius"));
            Assert.IsFalse(_messages.On(_page).IsOpen);
        }

        // The line has the first one in a few words, with its button. The mouse shows all of them in full.
        [Test]
        public void TheLineIsAboutTheFirstProblem()
        {
            SetupHint first = Hint("No bone"), second = Hint("Radius");
            second.AddFix("Set Radius", "How", () => { });
            NoticeMessage message = NoticeMessage.About(_selected, _page, new[] { first, second }, null);
            Assert.AreEqual("No bone", message.Text);
            Assert.AreEqual("No bone in full.\nRadius in full.", message.Tooltip);
            Assert.AreEqual(1, message.More);
            Assert.IsTrue(message.IsProblem);
            Assert.IsNull(message.Action, "It would be about the second one.");

            first.AddFix("Set Tip Offset", "How", () => { });
            first.AddFix("Ignore", "How", () => { });
            message = NoticeMessage.About(_selected, _page, new[] { first, second }, null);
            Assert.AreEqual("Set Tip Offset", message.Action);
            Assert.AreEqual("How", message.ActionTooltip);
            message = NoticeMessage.About(_selected, _page, new[] { new SetupHint("Only in full.", null) }, null);
            Assert.AreEqual("Only in full.", message.Text);
            Assert.AreEqual(0, message.More);
            Assert.AreEqual(0, new NoticeMessage { Text = "3 problems" }.More);
        }

        // Problems are found again after every change, and a button built before does what the new one says.
        [Test]
        public void AButtonIsFoundByItsNames()
        {
            int fixes = 0;
            SetupHint hint = Hint("No bone"), again = Hint("No bone");
            hint.AddFix("Set Tip Offset", "How", () => fixes += 1);
            again.AddFix("Set Tip Offset", "How", () => fixes += 100);
            SayHints(hint);
            SayHints(again);
            NoticeMessage message = _messages.On(_page);
            Assert.AreSame(again.Fixes.Single(), message.FindFix("No bone in full.", "Set Tip Offset"));
            Assert.IsNull(message.FindFix("No bone in full.", "Set Radius"));
            Assert.IsNull(message.FindFix("Radius in full.", "Set Tip Offset"));
            Assert.IsNull(new NoticeMessage { Text = "3 problems" }.FindFix("3 problems", "Show"));
            message.AfterFix();
            Assert.AreEqual(1, _refreshes);
        }

        private void SayCount(string text) => _messages.Say(new NoticeMessage { Owner = _page, Page = _page, Text = text, IsProblem = true });

        private void SayHints(params SetupHint[] hints) => _messages.Say(NoticeMessage.About(_selected, _page, hints, () => _refreshes++));

        private static SetupHint Hint(string text) => new SetupHint(text + " in full.", text);
    }
}
