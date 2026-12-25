using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // One tab of YASP Manager. The window makes each page once, when it builds itself, so a page makes its controls in its
    // constructor and only fills them in Refresh. Everything a page shows comes from the scene, so nothing is lost when the window closes.
    internal abstract class YaspPage : VisualElement
    {
        private readonly VisualElement _content;

        // scrolls: what is added goes into a ScrollView of its own, which keeps its place while other pages are shown. Without it, the
        // page lays out its parts itself, for example a list that scrolls by itself.
        protected YaspPage(YaspManager window, bool scrolls = true)
        {
            Window = window;
            AddToClassList("yasp-page");
            if (scrolls)
            {
                var scroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
                scroll.AddToClassList("yasp-page__scroll");
                scroll.contentContainer.AddToClassList("yasp-page__end");
                hierarchy.Add(scroll);
                _content = scroll.contentContainer;
            }
            else _content = this;
            Foot = YaspUI.Line();
            Foot.AddToClassList("yasp-foot__page");
        }

        public override VisualElement contentContainer => _content;

        // The text of its tab.
        public abstract string Title { get; }

        protected YaspManager Window { get; }

        // What the window works on: this object and everything below it. Null when there is nothing.
        protected Transform RootObject => Window.RootObject;

        // A line in the foot of the window, below the preview, only while this page is shown. Empty: none. Hide and show it with ShowFoot.
        public VisualElement Foot { get; }

        public bool IsFootShown { get; private set; } = true;

        // Shown with the page, or not, when there is nothing to do there now.
        protected void ShowFoot(bool isShown)
        {
            if (IsFootShown == isShown) return;
            IsFootShown = isShown;
            Window.RefreshFoot();
        }

        // Says something in the line on the lower end of the page, until the user closes it or this page says something else. The same
        // text again changes nothing, so it can be called on every Refresh. action: the text of its button, null for none.
        protected void Say(string text, bool isProblem = false, string action = null, Action go = null) => Window.Notice.Say(this, text, isProblem, action, go);

        // Takes back what this page said.
        protected void Hush() => Window.Notice.Hush(this);

        // The page is shown now. Refresh follows right after it.
        public virtual void Enter() { }

        // The page isn't shown any more, or the window closes. Called once for every Enter.
        public virtual void Leave() { }

        // Another root object was chosen, or none. Refresh follows if the page is shown, and otherwise when it is shown again. What the
        // user closed was about the last one.
        public virtual void RootObjectChanged() => Hush();

        // Shows what is there now. Called after every change, undo and redo in the scene while the page is shown, a moment later when
        // they come one after the other. It must not replace controls that are still right: that would stop a click, or text that is
        // being typed.
        public virtual void Refresh() { }

        // For Handles: every event of every Scene view while the page is shown.
        public virtual void OnSceneGUI(SceneView view) { }
    }
}
