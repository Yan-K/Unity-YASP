using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;

namespace YanK.Yasp
{
    /// <summary>The shape of a <see cref="YaspCollider"/>.</summary>
    public enum ColliderShape
    {
        // Saved as numbers, so those never change.

        /// <summary>A ball.</summary>
        Sphere = 0,

        /// <summary>Along the Y axis, with round ends.</summary>
        Capsule = 1,

        /// <summary>Endless, facing along the Y axis. Bones stay on the side it faces.</summary>
        Plane = 2
    }

    // What a simulation reads of a collider in every frame, as it was in the last one. See YaspCollider.TakeFields.
    internal struct ColliderFields
    {
        // False before the first time.
        public bool HasValue;
        public bool KeepInside;
        public bool BonesAsSpheres;
        public ColliderShape Shape;
        public float Radius;
        public float Height;
        public Vector3 Position;
        public Vector3 RotationDegrees;
    }

    /// <summary>Something that chains can collide with. Only chains that have it in their list do, unless it is <see cref="IsGlobal"/>.</summary>
    [AddComponentMenu("YASP/YASP Collider")]
    public sealed class YaspCollider : YaspComponent
    {
        private const int kDataVersion = 1;

        [SerializeField, NotKeyable, Tooltip("The collider moves with this object. Empty: this object")]
        private Transform root;

        [SerializeField, NotKeyable] private ColliderShape shape;

        [SerializeField, Min(0f), Tooltip("In local space")]
        private float radius = 0.1f;

        [SerializeField, Min(0f), Tooltip("Including the round ends, in local space")]
        private float height = 0.3f;

        [SerializeField, Tooltip("Middle of the shape, in local space")]
        private Vector3 position;

        [SerializeField, Tooltip("In local space")]
        private Vector3 rotationDegrees;

        [SerializeField, Tooltip("Keep bones inside instead of outside")]
        private bool keepInside;

        [SerializeField, Tooltip("Only the ends of bones collide, as balls, instead of their whole length")]
        private bool bonesAsSpheres;

        [SerializeField, NotKeyable, Tooltip("Every chain in the scene collides with this, also those of other characters, without having it in its list")]
        private bool isGlobal;

        /// <summary>The object the collider moves with. Null: the object of this component.</summary>
        public Transform Root
        {
            get => root;
            set => SetReference(ref root, value, ComponentChanges.References | ComponentChanges.Reset);
        }

        /// <summary>The shape.</summary>
        public ColliderShape Shape
        {
            get => shape;
            set => Set(ref shape, value);
        }

        /// <summary>The radius of a sphere or capsule, in the local space of the object.</summary>
        public float Radius
        {
            get => radius;
            set => Set(ref radius, SettingRange.Limit(value, 0f));
        }

        /// <summary>The height of a capsule including its round ends, in the local space of the object.</summary>
        public float Height
        {
            get => height;
            set => Set(ref height, SettingRange.Limit(value, 0f));
        }

        /// <summary>The middle of the shape, in the local space of the object.</summary>
        public Vector3 Position
        {
            get => position;
            set => Set(ref position, SettingRange.Limit(value));
        }

        /// <summary>The rotation of the shape, in the local space of the object. Angles as in the Inspector of a Transform.</summary>
        public Vector3 RotationDegrees
        {
            get => rotationDegrees;
            set => Set(ref rotationDegrees, SettingRange.Limit(value));
        }

        /// <summary>Whether bones are kept inside instead of outside.</summary>
        public bool KeepInside
        {
            get => keepInside;
            set => Set(ref keepInside, value);
        }

        /// <summary>Whether only the ends of bones collide, as balls, instead of their whole length.</summary>
        public bool BonesAsSpheres
        {
            get => bonesAsSpheres;
            set => Set(ref bonesAsSpheres, value);
        }

        /// <summary>
        /// Whether every chain in the scene collides with this, also those of other characters, without having it in its list. Only for
        /// chains with <see cref="YaspChain.UseGlobalColliders"/>.
        /// </summary>
        /// <remarks>
        /// A chain leaves out the global colliders that hang from its own bones. The place of one that a chain moves, or a constraint of another
        /// character, is the one that it had at the end of the last frame.
        /// </remarks>
        public bool IsGlobal
        {
            get => isGlobal;
            set => Set(ref isGlobal, value);
        }

        internal override int CurrentDataVersion => kDataVersion;

        internal override Transform AssignedSubject => root;

        // Whether any of these has changed since the last call. Then they are remembered. Animations change them without telling anyone, so
        // this is for every frame, and comparing single fields is by far the quickest way. NaN always counts as changed, and -0 is the same
        // as 0. A new setting has to be in here twice, which SettingChangeTests checks.
        internal bool TakeFields(ref ColliderFields last)
        {
            if (last.HasValue && shape == last.Shape && radius == last.Radius && height == last.Height && position.x == last.Position.x &&
                position.y == last.Position.y && position.z == last.Position.z && rotationDegrees.x == last.RotationDegrees.x &&
                rotationDegrees.y == last.RotationDegrees.y && rotationDegrees.z == last.RotationDegrees.z && keepInside == last.KeepInside &&
                bonesAsSpheres == last.BonesAsSpheres) return false;
            last.HasValue = true;
            last.Shape = shape;
            last.Radius = radius;
            last.Height = height;
            last.Position = position;
            last.RotationDegrees = rotationDegrees;
            last.KeepInside = keepInside;
            last.BonesAsSpheres = bonesAsSpheres;
            return true;
        }

        private protected override void LimitValues()
        {
            radius = SettingRange.Limit(radius, 0f);
            height = SettingRange.Limit(height, 0f);
            position = SettingRange.Limit(position);
            rotationDegrees = SettingRange.Limit(rotationDegrees);
        }

        private protected override void ListReferences(List<object> references) => references.Add(Subject);
    }
}
