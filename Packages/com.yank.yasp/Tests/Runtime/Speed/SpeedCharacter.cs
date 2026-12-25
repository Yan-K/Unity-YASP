using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;

namespace YanK.Yasp.Tests.Speed
{
    // What is different from the character that the goals are for.
    public enum Variant
    {
        None,
        NoColliders,
        NoConstraints,

        // The same number of bones in fewer chains.
        LongChains,
        AnimatedSettings,
        AnimatedBones
    }

    // The character that the goals of SpeedRow were set for before anything was measured. How its parts are connected wasn't given then.
    internal sealed class SpeedCharacter
    {
        public const int kBones = 250;
        public const int kChains = 40;
        public const int kLongChains = 10;
        public const int kColliders = 30;
        public const int kConstraints = 30;

        private const int kCollidersOfChain = 5;
        private const int kChainsOfClothes = 5;

        private readonly Vector3 _place;
        private readonly Transform[] _body = new Transform[kColliders];

        // Inactive. Nothing is simulated before Root is switched on.
        public SpeedCharacter(string name, Vector3 place, Variant variant = Variant.None)
        {
            _place = place;
            Root = new GameObject(name);
            Root.SetActive(false);
            Root.transform.localPosition = place;

            // Every bone of the body has two below it.
            for (int i = 0; i < _body.Length; i++)
            {
                _body[i] = New("Body " + i, i == 0 ? Root.transform : _body[(i - 1) / 2]);
                _body[i].localPosition = new Vector3(i % 2 == 0 ? 0.1f : -0.1f, 0.15f, 0f);
                var collider = _body[i].gameObject.AddComponent<YaspCollider>();
                collider.Shape = i % 2 == 0 ? ColliderShape.Capsule : ColliderShape.Sphere;
                collider.Radius = 0.05f;
                collider.Height = 0.2f;
                Colliders.Add(collider);
            }
            Clothes = New("Clothes", _body[0]).gameObject;

            // The objects are there in every variant, so that all have the same hierarchy.
            Transform[] targets = _body.Select((bone, i) => New("Target " + i, bone)).ToArray();
            var kinds = new[]
            {
                typeof(YaspPositionConstraint), typeof(YaspRotationConstraint), typeof(YaspScaleConstraint),
                typeof(YaspParentConstraint), typeof(YaspAimConstraint), typeof(YaspLookAtConstraint)
            };
            for (int i = 0; i < kConstraints && variant != Variant.NoConstraints; i++)
            {
                var constraint = (YaspConstraint)targets[i].gameObject.AddComponent(kinds[i % kinds.Length]);
                constraint.Sources.Add(new ConstraintSource(_body[i]));
                constraint.Sources.Add(new ConstraintSource(_body[(i + 1) % _body.Length]));
                Constraints.Add(constraint);
            }

            int chains = variant == Variant.LongChains ? kLongChains : kChains;
            for (int i = 0; i < chains; i++)
            {
                // A third of those that don't belong to the clothes hang from something that a constraint moves.
                Transform parent = i < kChainsOfClothes ? Clothes.transform : i % 3 == 0 ? targets[i % targets.Length] : _body[i % _body.Length];
                int bones = kBones / chains + (i < kBones % chains ? 1 : 0);
                Chains.Add(NewChain(parent, i, bones, variant));
            }
        }

        public static string Summary =>
            $"A character has {kChains} chains with {kBones} bones, {kCollidersOfChain} colliders for each chain out of {kColliders}, and {kConstraints} constraints.";

        public GameObject Root { get; }

        // Only chains are below it.
        public GameObject Clothes { get; }

        public List<YaspChain> Chains { get; } = new List<YaspChain>();
        public List<YaspCollider> Colliders { get; } = new List<YaspCollider>();
        public List<YaspConstraint> Constraints { get; } = new List<YaspConstraint>();

        // Like an animation that moves the whole body, without getting anywhere.
        public void Move(float time)
        {
            Root.transform.localPosition = _place + new Vector3(0.3f * math.sin(3f * time), 0f, 0f);
            for (int i = 0; i < _body.Length; i++) _body[i].localRotation = quaternion.EulerXYZ(0.2f * math.sin(4f * time + i), 0f, 0.1f * math.sin(3f * time));
        }

        private YaspChain NewChain(Transform parent, int index, int bones, Variant variant)
        {
            Transform root = null;
            for (int i = 0; i < bones; i++)
            {
                parent = New($"Chain {index} {i}", parent);
                parent.localPosition = new Vector3(0f, -0.05f, 0.02f);
                if (root == null) root = parent;
            }
            var chain = root.gameObject.AddComponent<YaspChain>();
            chain.Radius = 0.02f;
            chain.LimitMode = index % 2 == 0 ? LimitMode.Cone : LimitMode.None;
            chain.SettingsAreAnimated = variant == Variant.AnimatedSettings;
            chain.BonesAreAnimated = variant == Variant.AnimatedBones;
            if (variant != Variant.NoColliders)
                chain.Colliders = Enumerable.Range(index, kCollidersOfChain).Select(i => Colliders[i % Colliders.Count]).ToArray();
            return chain;
        }

        private static Transform New(string name, Transform parent)
        {
            Transform transform = new GameObject(name).transform;
            transform.SetParent(parent, false);
            return transform;
        }
    }
}
