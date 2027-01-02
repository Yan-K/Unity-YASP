using System;
using UnityEditor;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor
{
    // Every text in the editor comes from here, so adding a language only changes this file. The names and tooltips of settings
    // start out in the code of the components, and also pass through here.
    internal static class UiText
    {
        public const string Package = "YASP";

        // The name of YASP Manager, and its menus under Tools/YASP: the window, and the window on its Body tab
        public const string YaspManager = Package + " Manager";
        public const string BodySetup = "Body Setup";

        // Sections of an Inspector
        public const string Bones = "Bones";
        public const string Motion = "Motion";
        public const string Limits = "Limits";
        public const string Collision = "Collision";
        public const string Stretch = "Stretch";
        public const string Sources = "Sources";
        public const string Aim = "Aim";
        public const string Pose = "Pose";
        public const string Options = "Options";
        public const string Grab = "Grab";
        public const string Parameters = "Parameters";

        public const string UseCurve = "Change the value along the chain";
        public const string Curve = "Multiplies the value. Left: root of the chain, right: its end";

        public const string ChooseParameter = "Choose a Float parameter of the Animator";
        public const string NoParameter = "None";
        public const string NoFloatParameters = "The Animator has no Float parameters";
        public const string ChooseBoolParameter = "Choose a Bool parameter of the Animator";
        public const string NoBoolParameters = "The Animator has no Bool parameters";

        public const string AddSource = "Add a source";
        public const string AddEmptySource = "Add an empty source";
        public const string RemoveSource = "Remove this source";
        public const string MoveSource = "Move a source";
        public const string SourceWeight = "Weight: how much this source counts compared to the others";

        public const string Activate = "Activate";
        public const string ActivateAgain = "Activate Again";
        public const string ActivateTooltip = "Follow the sources from here: sets the rest pose and the offsets, so that the object stays where it is now";
        public const string ZeroOffsets = "Zero Offsets";
        public const string ZeroOffsetsTooltip = "Follow the sources exactly: sets the offsets to 0, so that the object goes to them";

        // The title of Options while it is closed, when a constraint moves another object than its own.
        public static string MovedObject(string name) => $"Constrained Object: {name}";

        public const string Presets = "Presets";
        public const string SavePreset = "Save as New Preset…";
        public const string SavePresetTitle = "Save Chain Preset";
        public const string ApplyPreset = "Apply Preset";

        public const string ShowSetupHints = "Show Setup Hints";
        public const string ShowSetupHintsTooltip = "Point out problems in the Inspectors of YASP components";

        // Preview
        public const string Preview = "Preview";
        public const string StopPreview = "Stop Preview";
        public const string PreviewTooltip = "Move this character without Play Mode, until it isn't selected any more. Nothing in the scene changes.";
        public const string PreviewBusyTooltip = "Stop the preview of the Animation window or Timeline first";

        // Tool: the name that it gave itself.
        public static string PreviewPausedBy(string tool) => $"Preview paused by {tool}";

        // Scene view
        public const string GrabChain = "Grab YASP Chain";
        public const string NothingToGrab =
            "No chain of this character can be grabbed. Switch on All Chains, or Can Be Grabbed in the Inspector of a chain.";
        public const string NothingToGrabInPlayMode = "No chain of this character can be grabbed. Switch on Can Be Grabbed in the Inspector of a chain.";
        public const string NoChainToGrab = "This character has no chain that is switched on.";
        public const string SceneDisplay = "Show in Scene View";
        public const string SceneDisplayTooltip = "The YASP components that are drawn in the Scene view";
        public const string EditYasp = "Edit YASP";
        public const string EditChainsTooltip = "Show the chains of the character, with their handles";
        public const string EditCollidersTooltip = "Show the colliders of the character, with their handles";
        public const string EditConstraintsTooltip = "Show the constraints of the character, with their handles";
        public const string SyncSelection = "Sync Selection";
        public const string SyncSelectionTooltip = "Select what is clicked";
        public const string DragChanges = "Drag changes";
        public const string DragValue = "Value";
        public const string DragValueTooltip = "Dragging a handle changes the value of the setting, which the curve multiplies along the chain";
        public const string DragThisBone = "This bone";
        public const string DragThisBoneTooltip = "Dragging a handle changes the curve of the setting only where this bone is, and switches the curve on";
        public const string AutoPreview = "Auto Preview";
        public const string AutoPreviewTooltip = "Start the preview of the selected character with this tool, and stop it when another tool is chosen";
        public const string GrabAllTooltip = "Also grab chains without Can Be Grabbed. Only in the preview, and nothing is saved.";

        // YASP Manager
        public const string Chains = "Chains";
        public const string Colliders = "Colliders";
        public const string Constraints = "Constraints";
        public const string Wind = "Wind";
        public const string Body = "Body";
        public const string RootObject = "Root Object";
        public const string RootObjectTooltip = "The object that the tabs work on, with everything below it";
        public const string Clear = "Clear";
        public const string None = "None";
        public const string CloseTooltip = "Close";
        // The line at the bottom of a tab about the problems of the selected ones.
        public const string ShowInFull = "Show all of it";
        public const string ShowLess = "Show less";

        // The preview in the foot of YASP Manager
        public const string WindowPreviewTooltip =
            "Move it without Play Mode, until another root object is chosen or the window closes. Nothing in the scene changes.";
        public const string GrabTooltip = "Pull bones with the mouse in the Scene view: chooses Grab YASP Chain";
        public const string Restart = "Restart";
        public const string RestartTooltip = "Start the preview again from the rest pose";
        public const string Speed = "Speed";
        public const string SpeedTooltip = "How fast the preview runs. 1: as fast as time passes, 0: it stands still";
        // Instead of Speed, while there can't be a preview: why, and in the tooltip what to do about it.
        public const string PlayModeIsOn = "Play Mode is on";
        public const string PlayModeIsOnTooltip = "The preview is only for Edit Mode. In Play Mode, chains and constraints move without it.";
        public const string NothingToPreview = "No chain or constraint";
        public const string NothingToPreviewTooltip = "The preview moves chains and constraints, and there is none here yet. Add one to a bone first.";
        public const string NotInOpenScene = "Not in an open scene";
        public const string NotInOpenSceneTooltip = "The preview needs the root object in a scene. Drag it into the Hierarchy, or open the prefab.";
        public const string OtherPreview = "Another preview is on";
        public const string TestMotion = "Test Motion";
        public const string TestMotionTooltip = "Moves the root object during the preview, so that its chains swing. Nothing of it stays in the scene.";
        public const string ControllerTooltip = "The Animator Controller that plays during the preview, without root motion";

        // The Body tab of YASP Manager
        public const string NoRootObject = "Drag a character here, or choose it in Root Object.";
        public const string BodyMesh = "Body Mesh";
        public const string BodyMeshTooltip =
            "The thickness of each part is measured on this mesh. Parts that it doesn't have are measured on the others. None: the mesh with the most parts";
        public const string GuessBones = "Guess Bones";
        public const string GuessBonesTooltip = "Find bones by their names where the Avatar of a Humanoid doesn't say them";
        public const string AllParts = "All";
        public const string Global = "Global";
        public const string GlobalTooltip = "Every chain in the scene collides with it, also those of other characters, without having it in its list";
        public const string Placed = "Placed";
        public const string PlacedTooltip = "It has the size and place that Place gives it";
        public const string Adjusted = "Adjusted";
        public const string AdjustedTooltip = "Its size or place was changed, or it wasn't placed here. Place leaves it as it is, Reset gives it the size of Place.";
        public const string NoBone = "No bone";
        public const string NoBoneTooltip = "Choose its bone under Bones";
        public const string Select = "Select";
        public const string SelectTooltip = "Select the collider, to change it in the Inspector or the Scene view";
        public const string Reset = "Reset";
        public const string ResetTooltip = "Give it the size and place that Place gives it";
        public const string ResetAll = "Reset All";
        public const string ResetAllTooltip = "Reset every collider that is Adjusted";
        public const string ShowShapesTooltip = "Show the colliders of the list in the Scene view, also the ones that aren't placed yet";
        public const string ShowShapes = "Show Shapes";
        public const string Place = "Place";
        public const string Remove = "Remove";
        public const string PlaceAndRemove = "Place and Remove";
        public const string PlaceUndo = "Place Colliders";
        public const string ResetUndo = "Reset Colliders";
        public const string UnusedCollidersTooltip = "They aren't Global and no chain has them in its Colliders, so nothing collides with them";
        public const string AddUnusedTooltip = "Add them to the Colliders of a chain";
        public const string NoMesh = "There is no mesh to measure, so the sizes come from the height of the character.";

        public static string UnusedColliders(int count) => count == 1 ? "1 collider isn't used yet" : $"{count} colliders aren't used yet";

        public static string NotInScene(string name) => $"“{name}” isn't in an open scene, so nothing can be placed. Drag it into the Hierarchy first.";

        public static string NoLength(string bone) => $"Nothing comes after “{bone}”, so its length is unknown. Choose another bone under Bones.";

        public static string StaysInLists(int chains) =>
            $"The colliders that are removed stay as missing in the lists of {chains} {(chains == 1 ? "chain" : "chains")}. Remove them there too.";

        // The lists of YASP Manager: Chains, Colliders, Constraints and Wind
        public const string Find = "Find";
        public const string FindTooltip = "Select it, and show it in the Scene view";
        public const string SwitchTooltip = "Switch it on or off. The box of a selected row does that for all selected ones.";
        public const string SwitchOn = "Switch On";
        public const string SwitchOff = "Switch Off";
        public const string Show = "Show";
        public const string ShowAll = "Show All";
        public const string ShowAllTooltip = "Also list the ones without problems";
        public const string PresetsTooltip = "Apply a preset to the selected chains, or save one";
        public const string AddCollider = "Add Collider";
        public const string AddColliderTooltip = "Add a collider to the Colliders of the selected chains";
        public const string RemoveCollider = "Remove Collider";
        public const string RemoveColliderTooltip = "Remove a collider from the Colliders of the selected chains";
        public const string AddToChains = "Add to Chains";
        public const string AddToChainsTooltip = "Add the selected colliders to the Colliders of a chain";
        public const string AllChains = "All Chains";
        public const string Missing = "Missing";
        public const string AddWind = "Add Wind";
        public const string AddWindTooltip = "Add a YASP Wind to the scene";
        public const string NewWind = "YASP Wind";
        // ⋮ of the window: where the lists are.
        public const string ListOnLeftWhenWide = "List on Left When Wide";
        public const string ListOnTop = "List on Top";
        public const string ListOnLeft = "List on Left";

        public static string Problems(int count) => count == 1 ? "1 problem" : $"{count} problems";

        public static string ChainCount(int shown, int all) => Count(shown, all, "chain", "chains");

        public static string ColliderCount(int shown, int all) => Count(shown, all, "collider", "colliders");

        public static string ConstraintCount(int shown, int all) => Count(shown, all, "constraint", "constraints");

        public static string WindCount(int shown, int all) => Count(shown, all, "wind", "winds");

        // "12 chains", or "3 of 12 chains" when a search or a filter hides some.
        private static string Count(int shown, int all, string one, string many) => (shown == all ? $"{all}" : $"{shown} of {all}") + " " + (all == 1 ? one : many);

        // "Parent Constraint".
        public static string ComponentName(Type type) => ObjectNames.NicifyVariableName(type.Name.StartsWith(Package, StringComparison.OrdinalIgnoreCase) ? type.Name.Substring(Package.Length) : type.Name);

        // "Parent", of a Parent Constraint.
        public static string ConstraintKind(Type type)
        {
            string name = ComponentName(type);
            const string end = " Constraint";
            return name.EndsWith(end, StringComparison.Ordinal) ? name.Substring(0, name.Length - end.Length) : name;
        }

        // The title of the Inspector of several components of one kind.
        public static string Several(Type type, int count) => $"{ComponentName(type)} ({count})";

        // What the list of the colliders and the menus say.
        public static string Name(ColliderShape shape) => shape.ToString();

        // One of several that look the same in a menu.
        public static string OneOf(int number, int count) => $"{number} of {count}";

        // A name in a menu that another one has too: where it is, or what else tells it apart.
        public static string WithPath(string name, string path) => string.IsNullOrEmpty(path) ? name : $"{name} {InBrackets(path)}";

        // Behind the name of an object, so that it doesn't look like a part of it.
        public static string InBrackets(string text) => $"({text})";

        // Hints. One sentence about what is wrong, and one about what to do.
        public const string NewerVersion = "A newer version of YASP saved this. Update YASP to use or change it.";
        public const string NoController = "The Animator has no controller, so nothing is written. Assign one in the Animator.";
        public const string AnimatorIsOff = "The Animator is switched off, so it doesn't use these values. Switch it on.";
        public const string MissingRoot = "The root was deleted, so nothing happens. Assign another one, or set Root to None to use this object.";
        public const string MissingObject =
            "The constrained object was deleted, so nothing happens. Assign another one, or set Constrained Object to None to use this object.";
        public const string NotActivated =
            "When it starts, the object jumps to its sources. Click Activate to keep it where it is now, or Zero Offsets if it should go there.";
        public const string MoveToSources = "Move to Sources";
        public const string MoveToSourcesTooltip = "Follow it instead: adds it to Sources, and sets Constrained Object to None";
        public const string MissingSource = "A source was deleted, so it is skipped. Assign another object or remove it.";
        public const string MissingCollider = "A collider was deleted, so it is skipped. Assign another one or remove it.";
        public const string NothingToMove = "No bone of this chain can move. Set Tip Offset, or check Ignored and Branch Mode.";
        public const string SetTipOffset = "Set Tip Offset";
        public const string SetTipOffsetTooltip = "Sets it to where the last bone probably ends";
        public const string IgnoredRoot = "The first bone is in Ignored, so nothing moves. Set Root to the next bone instead.";
        public const string NoRadius = "Radius is 0 along the whole chain, so it goes through spheres and capsules. Make it larger.";
        public const string NoRadiusForGlobals =
            "Radius is 0 along the whole chain, so it goes through global colliders. Make it larger, or switch off Global Colliders.";
        public const string SetRadius = "Set Radius";
        public const string SetRadiusTooltip = "Sets it to a fifth of the average bone length";
        public const string Loop = "These follow each other in a circle, so one of them can’t be right while all of them are on. Remove a source, collider or up object from one.";
        public const string OwnLoop = "This follows an object that it moves itself, so it can’t see where that ends up. Choose another object to follow.";
        public const string UnusedCollider = "No chain has this collider in its Colliders and it isn't Global, so nothing collides with it. Add it to a chain, or switch on Global.";

        public static string SharedObject(string name) =>
            $"Something else also controls “{name}”, and the lower one in the Hierarchy or Inspector wins. Remove one of them.";

        // With Smoothing, the lower one only goes a part of the way in every frame, starting from what the other one did.
        public static string SmoothedOver(string name) =>
            $"Two constraints control “{name}” and the lower one has Smoothing, so it stops between the two. Remove one of them.";

        // The root or constrained object. It works, so this only says what may not be meant, such as after copying a component.
        public static string OutsideRoot(string name) => $"“{name}” is part of another character.";

        public static string NothingToFollow(string name) =>
            $"“{name}” moves, but there is nothing to follow. To follow it, move it to Sources.";

        public static string InvalidPose(string name) => $"The Transform of “{name}” has values that aren't numbers. Enter new ones.";

        public static string MissingParameter(string name) =>
            $"The Animator has no parameter “{name}”, so nothing is written to it. Add it as a Float, or choose another one.";

        public static string NotAFloat(string name) =>
            $"The parameter “{name}” isn't a Float, so nothing is written to it. Choose another one.";

        public static string MissingBool(string name) =>
            $"The Animator has no parameter “{name}”, so nothing is written to it. Add it as a Bool, or choose another one.";

        public static string NotABool(string name) => $"The parameter “{name}” isn't a Bool, so nothing is written to it. Choose another one.";

        // The same hints in a few words: what is wrong. The top row of an Inspector has room for one, and shows the whole hint with the
        // mouse on it or after a click.
        public const string NewerVersionShort = "Saved by a newer YASP";
        public const string NoControllerShort = "The Animator has no controller";
        public const string AnimatorIsOffShort = "The Animator is switched off";
        public const string MissingRootShort = "The root was deleted";
        public const string MissingObjectShort = "The constrained object was deleted";
        public const string NotActivatedShort = "Not activated: it will jump";
        public const string NothingToFollowShort = "Nothing to follow";
        public const string MissingSourceShort = "A source was deleted";
        public const string MissingColliderShort = "A collider was deleted";
        public const string NothingToMoveShort = "No bone can move";
        public const string IgnoredRootShort = "The first bone is in Ignored";
        public const string NoRadiusShort = "Radius is 0";
        public const string NoRadiusForGlobalsShort = "Radius is 0 for global colliders";
        public const string LoopShort = "They follow each other in a circle";
        public const string OwnLoopShort = "It follows what it moves itself";
        public const string UnusedColliderShort = "Nothing collides with it";

        public static string SharedObjectShort(string name) => $"Something else also controls “{name}”";

        public static string SmoothedOverShort(string name) => $"Two constraints control “{name}”";

        public static string OutsideRootShort(string name) => $"“{name}” is part of another character";

        public static string InvalidPoseShort(string name) => $"“{name}” has values that aren't numbers";

        public static string MissingParameterShort(string name) => $"No parameter “{name}”";

        public static string NotAFloatShort(string name) => $"“{name}” isn't a Float";

        public static string NotABoolShort(string name) => $"“{name}” isn't a Bool";

        public static string Name(SceneDisplay display) => ObjectNames.NicifyVariableName(display.ToString());

        public static string Name(TestMotionKind kind) => ObjectNames.NicifyVariableName(kind.ToString());

        // Why the component of a row does nothing although it is switched on. Null: that isn't so.
        public static string Name(RowState state)
        {
            switch (state)
            {
                case RowState.ObjectOff: return "Object Off";
                case RowState.ActiveOff: return "Active Off";
                case RowState.NewerVersion: return "Newer Version";
                default: return null;
            }
        }

        public static string Tooltip(RowState state)
        {
            switch (state)
            {
                case RowState.ObjectOff: return "Its object, or one above it, is switched off, so it does nothing";
                case RowState.ActiveOff: return "Active of the constraint is off, so it does nothing";
                case RowState.NewerVersion: return NewerVersion;
                default: return null;
            }
        }

        // Why there can't be a preview, in a few words.
        public static string Name(PreviewObstacle obstacle)
        {
            switch (obstacle)
            {
                case PreviewObstacle.PlayMode: return PlayModeIsOn;
                case PreviewObstacle.NotInScene: return NotInOpenScene;
                case PreviewObstacle.NothingToPreview: return NothingToPreview;
                case PreviewObstacle.OtherPreview: return OtherPreview;
                default: return "";
            }
        }

        public static string Tooltip(PreviewObstacle obstacle)
        {
            switch (obstacle)
            {
                case PreviewObstacle.PlayMode: return PlayModeIsOnTooltip;
                case PreviewObstacle.NotInScene: return NotInOpenSceneTooltip;
                case PreviewObstacle.NothingToPreview: return NothingToPreviewTooltip;
                case PreviewObstacle.OtherPreview: return PreviewBusyTooltip;
                default: return "";
            }
        }

        public static string Name(BodyPart part) => ObjectNames.NicifyVariableName(part.ToString());

        public static string Label(SerializedProperty property)
        {
            // Where the name of the field isn't the best label. Sections already say what these are about.
            switch (property.name)
            {
                case "motionMode":
                case "limitMode": return "Mode";
                case "returnStrength": return "Return";
                case "limitPitchDegrees": return "Pitch";
                case "limitYawDegrees": return "Yaw";
                case "limitRollDegrees": return "Roll";
                case "teleportSpeed": return "Teleport Speed (m/s)";
                case "isGlobal": return "Global";
                case "useGlobalColliders": return "Global Colliders";
            }
            const string unit = " Degrees";
            string name = property.displayName;
            return name.EndsWith(unit, StringComparison.Ordinal) ? name.Substring(0, name.Length - unit.Length) : name;
        }

        public static string Tooltip(SerializedProperty property) => property.tooltip;

        // An object that a hint is about.
        public static string Link(Object obj) => obj is YaspComponent
            ? $"{obj.name} ({ObjectNames.NicifyVariableName(obj.GetType().Name.Substring("Yasp".Length))})"
            : obj.name;
    }
}
