using System;
using System.Collections;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor
{
    // The pieces YASP Manager is built from, taken from Yan-K Avatar Toolbox (MIT): a head of 21 px lines, underlined tabs, pages
    // of blocks with thin lines between them, and a foot with the main action. The looks are in YaspUI.uss.
    [NoAutoStaticsCleanup]
    internal static class YaspUI
    {
        public const string SheetPath = "Packages/com.yank.yasp/Editor/UI/YaspUI.uss";

        // Gives an element, and all that is in it, the look of the window.
        public static void Style(VisualElement root) => Style(root, "yasp-root");

        // Gives an Inspector of YASP its look, wherever it is shown: in the Inspector window, YASP Manager or the Project Settings.
        public static void StyleInspector(VisualElement root) => Style(root, "yasp-inspector");

        private static void Style(VisualElement root, string className)
        {
            root.AddToClassList(className);
            root.EnableInClassList("yasp-light", !EditorGUIUtility.isProSkin);
            var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(SheetPath);
            if (sheet != null && !root.styleSheets.Contains(sheet)) root.styleSheets.Add(sheet);
        }

        // ── Boxes and texts ──

        public static VisualElement Box(string className, params VisualElement[] children)
        {
            var box = new VisualElement();
            box.AddToClassList(className);
            foreach (VisualElement child in children)
                if (child != null) box.Add(child);
            return box;
        }

        // What the window works on, above the tabs.
        public static VisualElement Head(params VisualElement[] lines) => Box("yasp-head", lines);

        // One line of controls, 21 px high, with even gaps.
        public static VisualElement Line(params VisualElement[] children) => Box("yasp-line", children);

        // Part of a page, with a thin line below it.
        public static VisualElement Block(params VisualElement[] children) => Box("yasp-block", children);

        // Takes the room that is left in a line.
        public static VisualElement Space() => Box("yasp-space");

        public static Label Text(string text, string className = "yasp-text")
        {
            var label = new Label(text);
            label.AddToClassList(className);
            return label;
        }

        // A bold title of a block, and what stands at the end of its line.
        public static VisualElement Title(string text, params VisualElement[] after)
        {
            VisualElement title = Box("yasp-title", Text(text, "yasp-title__text"));
            foreach (VisualElement child in after) title.Add(child);
            return title;
        }

        // A name and its control, the control as wide as in every other row.
        public static VisualElement Row(string text, VisualElement control, params VisualElement[] after)
        {
            Label label = Text(text, "yasp-row__label");
            // As on the fields of an Inspector. Without one, the name itself, which may be cut off.
            label.tooltip = string.IsNullOrEmpty(control.tooltip) ? text : control.tooltip;
            control.AddToClassList(control is Toggle ? "yasp-row__toggle" : "yasp-row__control");
            VisualElement row = Box("yasp-row", label, control);
            foreach (VisualElement child in after) row.Add(child);
            return row;
        }

        // Where there is nothing yet: one line, and what can be done about it.
        public static VisualElement Empty(string text, params VisualElement[] children)
        {
            VisualElement empty = Box("yasp-empty", Text(text, "yasp-empty__text"));
            foreach (VisualElement child in children) empty.Add(child);
            return empty;
        }

        // ── Buttons ──

        // A button with an icon of YaspIcon, a text, or both.
        public static Button Button(string icon, string text, Action clicked, string tip = null, float size = 13f)
        {
            var button = new Button(clicked) { tooltip = tip };
            button.AddToClassList("yasp-button");
            if (icon != null)
            {
                var picture = new YaspIcon(icon, size);
                button.Add(picture);
                // Painted in the color of the text, which changes with the mouse on it.
                button.RegisterCallback<PointerEnterEvent>(_ => picture.MarkDirtyRepaint());
                button.RegisterCallback<PointerLeaveEvent>(_ => picture.MarkDirtyRepaint());
            }
            if (text == null) return button;
            Label label = Text(text, "yasp-button__text");
            label.EnableInClassList("yasp-button__after", icon != null);
            button.Add(label);
            return button;
        }

        // Only an icon, with no frame until the mouse is on it.
        public static Button Flat(string icon, Action clicked, string tip, float size = 13f)
        {
            Button button = Button(icon, null, clicked, tip, size);
            button.AddToClassList("yasp-button--flat");
            return button;
        }

        // The one thing the page is for.
        public static Button Primary(string text, Action clicked, string tip = null)
        {
            Button button = Button(null, text, clicked, tip);
            button.AddToClassList("yasp-primary");
            return button;
        }

        // A button that opens a menu below it.
        public static Button Opener(string text, Func<GenericMenu> menu, string tip = null)
        {
            Button button = null;
            button = Button(null, text, () => Drop(menu(), button), tip);
            var arrow = new YaspIcon(YaspIcon.Down, 9f);
            arrow.AddToClassList("yasp-button__arrow");
            button.Add(arrow);
            return button;
        }

        // The text of a button made here.
        public static string TextOf(Button button) => button.Q<Label>(className: "yasp-button__text")?.text ?? button.text;

        // Another text on a button made here.
        public static void SetText(Button button, string text)
        {
            Label label = button.Q<Label>(className: "yasp-button__text");
            if (label != null) label.text = text;
        }

        // Buttons that stand together as one.
        public static VisualElement Segment(params Button[] buttons)
        {
            VisualElement segment = Box("yasp-segment", buttons);
            if (buttons.Length == 0) return segment;
            buttons[0].AddToClassList("yasp-segment__first");
            buttons[buttons.Length - 1].AddToClassList("yasp-segment__last");
            return segment;
        }

        // Lit or not. Icons are painted in the color of the text, so they are painted again.
        public static void SetOn(VisualElement button, bool isOn)
        {
            button.EnableInClassList("yasp-on", isOn);
            button.Query<YaspIcon>().ForEach(icon => icon.MarkDirtyRepaint());
        }

        public static bool IsOn(VisualElement button) => button.ClassListContains("yasp-on");

        public static void Show(VisualElement element, bool isShown) => element.EnableInClassList("yasp-hidden", !isShown);

        public static bool IsShown(VisualElement element) => !element.ClassListContains("yasp-hidden");

        // Hidden, but keeps its room, so that columns stay in line.
        public static void Keep(VisualElement element, bool isVisible) => element.style.visibility = isVisible ? Visibility.Visible : Visibility.Hidden;

        // ── Small controls ──

        // A box to tick with its text behind it.
        public static Toggle Check(string text, bool value, Action<bool> changed, string tip = null)
        {
            var check = new Toggle { text = text, tooltip = tip };
            check.AddToClassList("yasp-check");
            check.SetValueWithoutNotify(value);
            check.RegisterValueChangedCallback(e =>
            {
                if (e.target == check) changed?.Invoke(e.newValue);
            });
            // A Toggle by itself takes no click that began with a modifier key held.
            bool isHeld = false;
            check.RegisterCallback<PointerDownEvent>(e => isHeld = e.ctrlKey || e.shiftKey || e.altKey || e.commandKey, TrickleDown.TrickleDown);
            check.RegisterCallback<ClickEvent>(e =>
            {
                if (e.button == 0 && isHeld && check.enabledInHierarchy) check.value = !check.value;
            });
            return check;
        }

        // A name that doesn't fit in a narrow window ends in "…", instead of being cut in the middle of a letter. The toggle can then
        // get narrower: in Unity 2022.3 it would otherwise push what comes after it out of the window.
        public static Toggle EndWithDots(Toggle toggle)
        {
            toggle.style.flexShrink = 1f;
            toggle.style.minWidth = 0f;
            Label text = toggle.Q<Label>(className: Toggle.textUssClassName);
            if (text == null) return toggle;
            for (VisualElement e = text; e != toggle; e = e.parent)
            {
                e.style.flexShrink = 1f;
                e.style.minWidth = 0f;
                e.style.overflow = Overflow.Hidden;
            }
            text.style.whiteSpace = WhiteSpace.NoWrap;
            text.style.textOverflow = TextOverflow.Ellipsis;
            return toggle;
        }

        // A search field; every key that changes the text is a new search.
        public static ToolbarSearchField Search(string value, Action<string> changed)
        {
            var search = new ToolbarSearchField();
            search.AddToClassList("yasp-search");
            search.SetValueWithoutNotify(value ?? string.Empty);
            search.RegisterValueChangedCallback(e => changed?.Invoke(e.newValue ?? string.Empty));
            return search;
        }

        // A list that only builds the rows that show, all of one height. A row is used for one item after another: look the item up
        // when something happens, never keep it from bind. Not inside a ScrollView.
        public static ListView List(IList items, float height, Func<VisualElement> make, Action<VisualElement, int> bind)
        {
            var list = new ListView(items, height, make, bind)
            {
                selectionType = SelectionType.None,
                showAlternatingRowBackgrounds = AlternatingRowBackground.None,
                virtualizationMethod = CollectionVirtualizationMethod.FixedHeight,
            };
            list.AddToClassList("yasp-list");
            return list;
        }

        // ── Dropping ──

        // Takes what is dragged onto an element, except where TakesDropAt says no.
        public static void OnDrop(VisualElement area, Func<bool> takes, Action drop)
        {
            bool Elsewhere(EventBase e) => !TakesDropAt(area, e.target as VisualElement);
            area.AddToClassList("yasp-takes-drops");
            // On the way down: a ListView in the area stops these events, also when nothing in it can be reordered.
            area.RegisterCallback<DragUpdatedEvent>(e =>
            {
                bool elsewhere = Elsewhere(e), ours = !elsewhere && takes();
                area.EnableInClassList("yasp-drop", ours);
                if (elsewhere)
                {
                    // Until something there takes it, which hears of it after this.
                    DragAndDrop.visualMode = DragAndDropVisualMode.None;
                    return;
                }
                DragAndDrop.visualMode = ours ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            area.RegisterCallback<DragPerformEvent>(e =>
            {
                area.RemoveFromClassList("yasp-drop");
                if (Elsewhere(e) || !takes()) return;
                DragAndDrop.AcceptDrag();
                e.StopPropagation();
                drop();
            }, TrickleDown.TrickleDown);
            area.RegisterCallback<DragLeaveEvent>(_ => area.RemoveFromClassList("yasp-drop"));
            area.RegisterCallback<DragExitedEvent>(_ => area.RemoveFromClassList("yasp-drop"));
        }

        // Leaves what is dragged onto an element to what is in it, also between its fields, instead of the drop area around it.
        public static void NoDrop(VisualElement element) => element.AddToClassList("yasp-no-drop");

        // Whether a drop area takes what is dragged onto an element in it. Not on an object field or in another drop area, which take it
        // themselves, and not in what NoDrop keeps out.
        internal static bool TakesDropAt(VisualElement area, VisualElement target)
        {
            for (VisualElement at = target; at != null && at != area; at = at.parent)
                if (at is ObjectField || at.ClassListContains("yasp-takes-drops") || at.ClassListContains("yasp-no-drop")) return false;
            return true;
        }

        // ── Menus ──

        // Gets the menus in place of the user, for tests: an open menu stops the whole editor.
        internal static Action<GenericMenu> MenuTaker = null;

        public static void Drop(GenericMenu menu, VisualElement under) => Drop(menu, under.worldBound);

        public static void Drop(GenericMenu menu, Rect place)
        {
            if (menu == null) return;
            if (MenuTaker != null) MenuTaker(menu);
            else menu.DropDown(place);
        }

        // A name in a menu: a slash would open another menu.
        public static GUIContent Item(string name) => new GUIContent(name.Replace('/', '∕'));
    }
}
