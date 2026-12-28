using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEngine;
using YanK.Yasp.Core;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Editor
{
    // Something about the setup that isn't right or may not be what was meant.
    internal sealed class SetupHint
    {
        public readonly string Text;

        // What is wrong, in a few words, for the top row of an Inspector.
        public readonly string Short;

        // What else it is about, for the user to click on.
        public readonly List<Object> Links = new List<Object>();

        // The buttons that do something about it. Empty: there are none.
        public readonly List<SetupFix> Fixes = new List<SetupFix>();

        // The checked components that it is about, also when Links leaves them out. The lists of YASP Manager mark them.
        public readonly List<YaspComponent> Components = new List<YaspComponent>();

        public SetupHint(string text, string shortText)
        {
            Text = text;
            Short = shortText;
        }

        // Apply: for one component, which can be deleted by then. The button with this name does it for all of them.
        public void AddFix(string name, string tooltip, Action apply)
        {
            SetupFix fix = Fixes.Find(other => other.Name == name);
            if (fix == null) Fixes.Add(fix = new SetupFix(name, tooltip));
            fix.Steps.Add(apply);
        }
    }

    // A button of a hint.
    internal sealed class SetupFix
    {
        public readonly string Name;
        public readonly string Tooltip;
        public readonly List<Action> Steps = new List<Action>();

        public SetupFix(string name, string tooltip)
        {
            Name = name;
            Tooltip = tooltip;
        }

        // One step for undo, also with several components.
        public void Apply()
        {
            Undo.IncrementCurrentGroup();
            foreach (Action step in Steps) step();
            Undo.SetCurrentGroupName(Name);
        }
    }

    // Finds the hints for the selected components. Has to look at their whole characters, as most are about several components.
    internal sealed class SetupCheck
    {
        private readonly HashSet<YaspComponent> _selected;
        private readonly List<SetupHint> _hints = new List<SetupHint>();

        // The global colliders around each root object, for HasGlobal. All those of a scene share one list.
        private readonly Dictionary<GameObject, List<YaspCollider>> _globals = new Dictionary<GameObject, List<YaspCollider>>();

        private readonly ChainShapes _shapes = new ChainShapes();

        // Follow each other in a circle, so where they end up is unknown.
        private readonly HashSet<YaspComponent> _inLoops = new HashSet<YaspComponent>();

        // At the top of the characters whose circles are found. Linked ones are looked at together.
        private readonly HashSet<Transform> _loopsFound = new HashSet<Transform>();

        private SetupCheck(IEnumerable<YaspComponent> selected) =>
            _selected = new HashSet<YaspComponent>(selected.Where(component => component != null));

        public static List<SetupHint> Run(IEnumerable<YaspComponent> selected)
        {
            var check = new SetupCheck(selected);
            check.FindMissingSubjects();
            check.FindSubjectsElsewhere();
            foreach (Transform root in check._selected.Select(HomeOf).Distinct().ToList()) check.CheckCharacter(root);
            foreach (YaspCollider collider in FindUnused(check._selected.OfType<YaspCollider>()))
                check.Add(UiText.UnusedCollider, UiText.UnusedColliderShort, collider);
            return check._hints;
        }

        // Those of the colliders that nothing collides with: they aren't global and no chain has them in its list. Any chain counts, also
        // one of another character. Files have no scene, so only what is in the same one counts there. Looks through each scene once.
        public static List<YaspCollider> FindUnused(IEnumerable<YaspCollider> colliders)
        {
            List<YaspCollider> unused = colliders.Where(collider => collider != null && !collider.IsGlobal && !collider.IsFromNewerVersion).ToList();
            var used = new HashSet<YaspCollider>();
            var tops = new HashSet<GameObject>();
            foreach (YaspCollider collider in unused)
            {
                if (tops.Contains(collider.transform.root.gameObject)) continue;
                foreach (GameObject top in TopsAround(collider.transform))
                {
                    if (!tops.Add(top)) continue;
                    foreach (YaspChain chain in top.GetComponentsInChildren<YaspChain>(true))
                        foreach (YaspCollider listed in chain.Colliders)
                            if (listed != null) used.Add(listed);
                }
            }
            unused.RemoveAll(used.Contains);
            return unused;
        }

        private static GameObject[] TopsAround(Transform transform)
        {
            GameObject root = transform.root.gameObject;
            if (EditorUtility.IsPersistent(root)) return new[] { root };
            // An object outside of any loaded scene, such as one of a preview, only has itself.
            try
            {
                return root.scene.GetRootGameObjects();
            }
            catch (ArgumentException)
            {
                return new[] { root };
            }
        }

        // Not from the description: it only has the colliders that a chain uses.
        private void FindMissingSubjects()
        {
            foreach (YaspComponent component in _selected)
            {
                if (component.Subject != null || component.IsFromNewerVersion) continue;
                if (component is YaspConstraint) Add(UiText.MissingObject, UiText.MissingObjectShort, component);
                else Add(UiText.MissingRoot, UiText.MissingRootShort, component);
            }
        }

        // It works like this, also on purpose. But after copying a component to another character, it often still has the old root.
        private void FindSubjectsElsewhere()
        {
            foreach (YaspComponent component in _selected)
            {
                if (component.Subject == null || component.IsFromNewerVersion || HomeOf(component) == component.transform.root) continue;
                string name = component.Subject.name;
                Add(UiText.OutsideRoot(name), UiText.OutsideRootShort(name), component, component.Subject);
            }
        }

        // The top of the character that the component belongs to. As in the simulation, what it controls counts and not where it is.
        private static Transform HomeOf(YaspComponent component) => (component.Subject != null ? component.Subject : component.transform).root;

        // Everything on the character, and those of the checked components that control something on it from elsewhere.
        private YaspComponent[] ComponentsAround(Transform root) =>
            root.GetComponentsInChildren<YaspComponent>(true).Union(_selected.Where(component => HomeOf(component) == root)).ToArray();

        private void CheckCharacter(Transform root)
        {
            YaspComponent[] components = ComponentsAround(root);
            // The others belong to another character. Colliders can stay: a description only has those that something here uses or moves.
            IEnumerable<YaspComponent> own = components.Where(component => component is YaspCollider || HomeOf(component) == root);
            SceneDescription description = SceneDescriptionBuilder.Build(root, own);
            foreach (SceneProblem problem in description.Problems)
            {
                if (problem.Kind == ProblemKind.InvalidPose)
                {
                    List<YaspComponent> controlling = _selected.Where(component => Controls(component, problem.Object)).ToList();
                    string name = problem.Object.name;
                    if (controlling.Count > 0) About(Add(UiText.InvalidPose(name), UiText.InvalidPoseShort(name), problem.Object), controlling);
                }
                else if (_selected.Contains(problem.Component) || _selected.Contains(problem.Other)) AddProblem(problem);
            }
            AddLoops(root, components, description);
            AddMissingRadii(description);
            AddMisplacedObjects(description);
            AddJumps(description);
        }

        private void AddProblem(SceneProblem problem)
        {
            switch (problem.Kind)
            {
                case ProblemKind.NothingToMove:
                    var chain = (YaspChain)problem.Component;
                    if (chain.Ignored.Contains(chain.Subject)) Add(UiText.IgnoredRoot, UiText.IgnoredRootShort, chain);
                    else
                    {
                        SetupHint hint = Add(UiText.NothingToMove, UiText.NothingToMoveShort, chain);
                        if (TipOffsetFix.TryGuess(_shapes.Get(chain), out Vector3 tip))
                            hint.AddFix(UiText.SetTipOffset, UiText.SetTipOffsetTooltip, () => TipOffsetFix.Apply(chain, tip));
                    }
                    break;
                // Only objects that are gone. A field that nobody has filled in yet already shows that.
                case ProblemKind.MissingCollider:
                    if (YanK.Yasp.Compat.IsMissing(((YaspChain)problem.Component).Colliders[problem.Item]))
                        Add(UiText.MissingCollider, UiText.MissingColliderShort, problem.Component);
                    break;
                case ProblemKind.MissingSource:
                    if (YanK.Yasp.Compat.IsMissing(((YaspConstraint)problem.Component).ReadSource(problem.Item).Transform))
                        Add(UiText.MissingSource, UiText.MissingSourceShort, problem.Component);
                    break;
                // SimBlock.SharedNodes also has those that don't get in each other's way, such as a scale constraint.
                case ProblemKind.SharedObject:
                    (string Text, string Short)? sharing = DescribeSharing(problem);
                    if (sharing != null) Add(sharing.Value.Text, sharing.Value.Short, problem.Component, problem.Other);
                    break;
            }
        }

        // The component of the problem is the lower one. Null where it is often on purpose. The documentation says what happens then,
        // so it takes no room in the Inspector.
        private static (string Text, string Short)? DescribeSharing(SceneProblem problem)
        {
            string name = problem.Object.name;
            // The constraint runs first and the physics starts from its result.
            if (problem.Component is YaspChain != problem.Other is YaspChain) return null;
            // The lower one blends with the result of the other one.
            if (problem.Component is YaspConstraint { ObjectIsAnimated: true }) return null;
            return problem.Component is YaspConstraint { SmoothingSeconds: > 0f }
                ? (UiText.SmoothedOver(name), UiText.SmoothedOverShort(name))
                : (UiText.SharedObject(name), UiText.SharedObjectShort(name));
        }

        // Also those that go through other characters.
        private void AddLoops(Transform root, YaspComponent[] all, SceneDescription description)
        {
            if (!_loopsFound.Add(root)) return;
            List<SceneRoot> linked = FindLinked(root, all);
            if (linked.Count > 1)
            {
                foreach (SceneRoot other in linked) _loopsFound.Add(other.Object);
                description = SceneDescriptionBuilder.Build(linked.ConvertAll(other => other.Object), linked.SelectMany(other => other.Members).Select(member => member.Component));
            }
            if (description.Chains.Count + description.Constraints.Count == 0) return;
            using var block = new SimBlock(description.Simulation);
            foreach (TaskLoop loop in block.Loops)
            {
                var components = new Object[loop.TaskCount];
                for (int i = 0; i < components.Length; i++)
                {
                    SimTask task = block.Data.Tasks[loop.FirstTask + i];
                    components[i] = task.Kind == TaskKind.Chain
                        ? (Object)description.Chains[task.Index].Component
                        : description.Constraints[task.Index].Component;
                    _inLoops.Add((YaspComponent)components[i]);
                }
                if (components.Any(component => _selected.Contains((YaspComponent)component)))
                {
                    if (components.Length == 1) Add(UiText.OwnLoop, UiText.OwnLoopShort, components);
                    else Add(UiText.Loop, UiText.LoopShort, components);
                }
            }
        }

        // Itself, and with it those that the driver simulates together because of what follows or touches something in another one. Only
        // looks at others while something does.
        private List<SceneRoot> FindLinked(Transform root, YaspComponent[] components)
        {
            var roots = new List<SceneRoot> { new SceneRoot(root) };
            SceneRoot Get(Transform top)
            {
                SceneRoot known = roots.Find(other => other.Object == top);
                if (known == null) roots.Add(known = new SceneRoot(top));
                return known;
            }
            // Gets longer on the way.
            for (int i = 0; i < roots.Count; i++)
            {
                // By what they control, which can be in another character than the component.
                var homes = new HashSet<SceneRoot>();
                foreach (YaspComponent component in i == 0 ? components : ComponentsAround(roots[i].Object))
                {
                    if (component.Subject == null || component.IsFromNewerVersion) continue;
                    SceneRoot home = Get(component.Subject.root);
                    home.Members.Add(new Member(component));
                    homes.Add(home);
                }
                foreach (SceneRoot home in homes)
                {
                    SceneLinks.Find(home);
                    foreach (Transform obj in home.Links) Get(obj.root);
                }
            }
            return SceneLinks.Group(roots) ? roots : roots.GetRange(0, 1);
        }

        // Assigned as the object that moves, but nothing is assigned to follow: probably in the wrong field. A source that was deleted has
        // a hint of its own.
        private void AddMisplacedObjects(SceneDescription description)
        {
            foreach (YaspConstraint constraint in SelectedConstraints(description))
            {
                if (constraint.Subject == constraint.transform || ActivationCheck.SourcesOf(constraint).Any()) continue;
                if (Enumerable.Range(0, constraint.SourceCount).Any(i => YanK.Yasp.Compat.IsMissing(constraint.GetSource(i).Transform))) continue;
                string name = constraint.Subject.name;
                SetupHint hint = Add(UiText.NothingToFollow(name), UiText.NothingToFollowShort, constraint, constraint.Subject);
                hint.AddFix(UiText.MoveToSources, UiText.MoveToSourcesTooltip, () => SourcesFix.Apply(constraint));
            }
        }

        // In Play Mode everything is where the constraints have already put it.
        private void AddJumps(SceneDescription description)
        {
            YaspConstraint[] constraints = SelectedConstraints(description)
                .Where(constraint => !_inLoops.Contains(constraint) && ActivationCheck.IsUndecided(constraint)).ToArray();
            if (constraints.Length == 0 || EditorApplication.isPlaying) return;
            CharacterPreview.instance.WithOwnPoses(() =>
            {
                foreach (YaspConstraint constraint in constraints.Where(ActivationCheck.Jumps))
                {
                    SetupHint hint = Add(UiText.NotActivated, UiText.NotActivatedShort, constraint);
                    hint.AddFix(UiText.Activate, UiText.ActivateTooltip, () => ConstraintActivator.Activate(constraint));
                    hint.AddFix(UiText.ZeroOffsets, UiText.ZeroOffsetsTooltip, () => ConstraintActivator.ZeroOffsets(constraint));
                }
            });
        }

        private IEnumerable<YaspConstraint> SelectedConstraints(SceneDescription description) =>
            description.Constraints.Select(constraint => constraint.Component).Where(constraint => _selected.Contains(constraint));

        // Whether it only stops bones that have a radius. Planes and Keep Inside stop the others too.
        private static bool NeedsRadius(YaspCollider collider) => collider.Shape != ColliderShape.Plane && !collider.KeepInside;

        private void AddMissingRadii(SceneDescription description)
        {
            for (int i = 0; i < description.Chains.Count; i++)
            {
                YaspChain chain = description.Chains[i].Component;
                // With animated settings, the radius can come from an animation.
                if (!_selected.Contains(chain) || chain.SettingsAreAnimated) continue;
                ChainDescription bones = description.Simulation.Chains[i];
                bool isInList = bones.Colliders.Any(collider => NeedsRadius(description.Colliders[collider]));

                CurvePosition[] places = description.Chains[i].CurvePositions;
                if (HasRadius(chain.Radius, places)) continue;
                float suggested = SuggestRadius(description.Simulation, bones.Nodes, places);
                // No bone has a length, so none of them moves anyway.
                if (suggested <= 0f) continue;
                if (!isInList && !HasGlobal(chain)) continue;
                SetupHint hint = isInList ? Add(UiText.NoRadius, UiText.NoRadiusShort, chain) : Add(UiText.NoRadiusForGlobals, UiText.NoRadiusForGlobalsShort, chain);
                bool curveIsZero = !HasRadius(chain.Radius.WithValue(suggested), places);
                hint.AddFix(UiText.SetRadius, UiText.SetRadiusTooltip, () => RadiusFix.Apply(chain, suggested, curveIsZero));
            }
        }

        // Whether the chain could collide with one now that needs a radius. That can be one of another character. Files have no scene, so
        // only what is in the same one counts there.
        private bool HasGlobal(YaspChain chain)
        {
            if (!chain.UseGlobalColliders) return false;
            GameObject root = chain.transform.root.gameObject;
            if (!_globals.TryGetValue(root, out List<YaspCollider> globals))
            {
                // Nothing in a file counts as active.
                bool isFile = EditorUtility.IsPersistent(root);
                _globals[root] = globals = new List<YaspCollider>();
                foreach (GameObject top in TopsAround(chain.transform))
                {
                    globals.AddRange(top.GetComponentsInChildren<YaspCollider>(true)
                        .Where(collider => collider.IsGlobal && (isFile ? collider.enabled : collider.IsRunning) && NeedsRadius(collider)));
                    _globals[top] = globals;
                }
            }
            return globals.Any(chain.UsesGlobal);
        }

        private static bool HasRadius(CurveValue radius, CurvePosition[] places) =>
            places.Any(place => HasBone(place) && (radius.Evaluate(place.Joint) > 0f || radius.Evaluate(place.EndOfBone) > 0f));

        // A fifth of the average bone length, with two digits. Enough to keep the chain visibly outside, and not so much that it already
        // touches what is next to it. In local space, because the bones scale the radius too.
        private static float SuggestRadius(SimDescription simulation, List<int> nodes, CurvePosition[] places)
        {
            var starts = new HashSet<int>(nodes.Where((_, i) => HasBone(places[i])));
            float[] lengths = nodes.Select(node => simulation.Nodes[node])
                .Where(node => starts.Contains(node.Parent))
                .Select(node => ((Vector3)node.Rest.Position).magnitude)
                .Where(length => length > 0f)
                .ToArray();
            if (lengths.Length == 0) return 0f;
            return float.Parse((lengths.Average() / 5f).ToString("G2", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }

        private static bool HasBone(CurvePosition place) => place.EndOfBone > 0f;

        // The same hint for several things is only one. With one component selected there is no need to say which one it is.
        private SetupHint Add(string text, string shortText, params Object[] about)
        {
            SetupHint hint = _hints.Find(other => other.Text == text);
            if (hint == null) _hints.Add(hint = new SetupHint(text, shortText));
            foreach (Object obj in about)
            {
                bool isSelected = obj is YaspComponent component && _selected.Contains(component);
                if ((!isSelected || _selected.Count > 1) && !hint.Links.Contains(obj)) hint.Links.Add(obj);
            }
            About(hint, about.OfType<YaspComponent>().Where(_selected.Contains));
            return hint;
        }

        private static void About(SetupHint hint, IEnumerable<YaspComponent> components)
        {
            foreach (YaspComponent component in components)
                if (!hint.Components.Contains(component)) hint.Components.Add(component);
        }

        private static bool Controls(YaspComponent component, Transform transform)
        {
            Transform subject = component.Subject;
            return subject != null && (component is YaspChain ? transform.IsChildOf(subject) : transform == subject);
        }
    }
}
