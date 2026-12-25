using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Manager
{
    // A character made of plain objects, 1.6 m tall and facing +Z, with a mesh of simple shapes around its bones: tubes around arms and
    // legs, a ball for the head and boxes for chest and hips. Without Unity, so also for the tests that run outside of it.
    public abstract class BodyFixture : SceneFixture
    {
        // The sizes of the mesh, in meters.
        private protected const float kUpperArm = 0.045f, kForearm = 0.035f, kHand = 0.03f, kHandLength = 0.18f, kThigh = 0.07f, kCalf = 0.05f;
        private protected const float kHead = 0.1f, kChestDepth = 0.1f, kHipsDepth = 0.11f, kDepthMiddle = 0.01f;
        private protected static Vector3 HeadCenter => new Vector3(0f, 0.1f, 0.01f);

        // Where each bone is, as the character was made.
        private static (string Name, string Parent, Vector3 Place)[] Skeleton() => new[]
        {
            ("Hips", null, new Vector3(0f, 0.9f, 0f)),
            ("Spine", "Hips", new Vector3(0f, 1.05f, 0f)),
            ("Chest", "Spine", new Vector3(0f, 1.2f, 0f)),
            ("Neck", "Chest", new Vector3(0f, 1.42f, 0f)),
            ("Ribbon", "Chest", new Vector3(0f, 1.3f, 0.12f)),
            ("Head", "Neck", new Vector3(0f, 1.5f, 0f)),
            ("Left Shoulder", "Chest", new Vector3(-0.06f, 1.38f, 0f)),
            ("Left Upper Arm", "Left Shoulder", new Vector3(-0.18f, 1.38f, 0f)),
            ("Left Forearm", "Left Upper Arm", new Vector3(-0.46f, 1.38f, 0f)),
            ("Left Hand", "Left Forearm", new Vector3(-0.70f, 1.38f, 0f)),
            ("Left Finger", "Left Hand", new Vector3(-0.79f, 1.38f, 0f)),
            ("Left Thigh", "Hips", new Vector3(-0.09f, 0.85f, 0f)),
            ("Left Calf", "Left Thigh", new Vector3(-0.09f, 0.45f, 0f)),
            ("Left Foot", "Left Calf", new Vector3(-0.09f, 0.07f, 0f)),
            ("Left Toes", "Left Foot", new Vector3(-0.09f, 0.01f, 0.12f)),
        };

        private protected Transform _root;
        private protected readonly Dictionary<string, Transform> _bone = new Dictionary<string, Transform>();

        // Each bone turned this way, when the axes of bones shouldn't matter. The places stay the same.
        private protected System.Func<string, quaternion> _axes = _ => quaternion.identity;

        private protected Transform Bone(string name) => _bone[name];

        // NUnit keeps the fixture for all tests of a class.
        [SetUp]
        public void StraightAxes() => _axes = _ => quaternion.identity;

        private protected void BuildCharacter()
        {
            _bone.Clear();
            _root = New("Character");
            (string Name, string Parent, Vector3 Place)[] skeleton = Skeleton();
            var all = skeleton.Concat(skeleton.Where(b => b.Name.StartsWith("Left")).Select(b =>
                (b.Name.Replace("Left", "Right"), b.Parent?.Replace("Left", "Right"), Vector3.Scale(b.Place, new Vector3(-1f, 1f, 1f)))));
            foreach ((string name, string parent, Vector3 place) in all)
            {
                Transform bone = New(name);
                bone.localPosition = place;
                bone.localRotation = _axes(name);
                bone.SetParent(parent != null ? _bone[parent] : _root, true);
                _bone.Add(name, bone);
            }
        }

        private protected BodyBones Bones(bool guess = true) => BodyBones.Find(_root, guess);

        // Every part as the fixture made it: what the names find.
        private protected BodyBones Chosen()
        {
            var chosen = new Transform[BodyParts.Count];
            foreach (BodyPart part in BodyParts.All) chosen[(int)part] = Bone(ObjectNamesOf(part));
            return BodyBones.Find(_root, false, chosen);
        }

        private protected static string ObjectNamesOf(BodyPart part) => System.Text.RegularExpressions.Regex.Replace(part.ToString(), "(?<=[a-z])(?=[A-Z])", " ");

        // The mesh as it was made: every vertex follows one bone. Thicker: the left arms and legs are this much thicker, the right ones
        // thinner by the same.
        private protected SkinSample Skin(float thicker = 0f, bool withEars = false, bool withExtras = false)
        {
            var vertices = new List<Vector3>();
            var bones = new List<Transform>();
            var influences = new List<Influence>();
            void Add(string bone, Vector3 world)
            {
                int index = bones.IndexOf(Bone(bone));
                if (index < 0)
                {
                    index = bones.Count;
                    bones.Add(Bone(bone));
                }
                vertices.Add(world);
                influences.Add(new Influence(index, 1f));
            }

            foreach (string side in new[] { "Left", "Right" })
            {
                float more = side == "Left" ? thicker : -thicker;
                Tube(side + " Upper Arm", side + " Forearm", kUpperArm + more, Add);
                Tube(side + " Forearm", side + " Hand", kForearm + more, Add);
                Tube(side + " Thigh", side + " Calf", kThigh + more, Add);
                Tube(side + " Calf", side + " Foot", kCalf + more, Add);
                // The hand goes on past the finger bone.
                Vector3 wrist = Place(side + " Hand"), along = (Place(side + " Finger") - wrist).normalized;
                Ring(side + " Hand", wrist, wrist + along * kHandLength, kHand, Add);
                // Feet and shoulders, which belong to no part.
                Ring(side + " Foot", Place(side + " Foot"), Place(side + " Toes"), 0.04f, Add);
                Ring(side + " Shoulder", Place(side + " Shoulder"), Place(side + " Upper Arm"), 0.05f, Add);
            }

            // The head: a ball above the jaw, and the neck below it.
            Vector3 head = Place("Head") + HeadCenter;
            for (int ring = 0; ring <= 12; ring++)
                for (int i = 0; i < 32; i++)
                {
                    float up = math.radians(-30f + ring * 10f), around = math.radians(i * 360f / 32f);
                    Add("Head", head + new Vector3(math.cos(up) * math.sin(around), math.sin(up), math.cos(up) * math.cos(around)) * kHead);
                }
            if (withEars)
                foreach (float side in new[] { -1f, 1f })
                    for (int i = 0; i < 6; i++)
                        for (int j = 0; j < 4; j++) Add("Head", head + new Vector3(side * (kHead + 0.01f * i), 0.02f * j, 0f));
            Ring("Neck", Place("Neck"), Place("Head"), 0.05f, Add);
            // A high collar and boots, which follow the neck and the feet, but reach down over the chest and up over the calves. A big
            // bow on the chest, on a bone of its own.
            if (withExtras)
            {
                for (float x = -0.1f; x <= 0.1f; x += 0.01f)
                    for (float y = 1.17f; y <= 1.38f; y += 0.01f)
                        for (float z = 0.16f; z <= 0.185f; z += 0.01f) Add("Ribbon", new Vector3(x, y, z));
                Ring("Neck", Place("Neck") + Vector3.down * 0.12f, Place("Neck"), 0.06f, Add);
                foreach (string side in new[] { "Left", "Right" }) Ring(side + " Foot", Place(side + " Foot"), Place(side + " Foot") + Vector3.up * 0.3f, 0.07f, Add);
            }

            Box("Chest", 1.15f, 1.42f, 0.17f, kChestDepth, Add);
            Box("Spine", 1.0f, 1.15f, 0.15f, 0.09f, Add);
            Box("Hips", 0.75f, 1.0f, 0.16f, kHipsDepth, Add);

            Matrix4x4 mesh = _root.localToWorldMatrix;
            return new SkinSample
            {
                Name = "Body",
                Bones = bones.ToArray(),
                // The mesh is made with the character where it is now.
                BindPoses = bones.Select(b => math.mul(math.inverse((float4x4)b.localToWorldMatrix), (float4x4)mesh)).ToArray(),
                Vertices = vertices.Select(v => (Vector3)math.transform(math.inverse((float4x4)mesh), v)).ToArray(),
                FirstInfluence = Enumerable.Range(0, vertices.Count + 1).ToArray(),
                Influences = influences.ToArray(),
                BlendShapeCount = 10
            };
        }

        // Constraints, which only move these bones during the preview. Returns what the spine follows.
        private protected Transform BendDuringThePreview()
        {
            Turn("Left Thigh", new float3(-50f, 0f, 0f));
            return Turn("Spine", new float3(25f, 10f, 0f));

            Transform Turn(string bone, float3 degrees)
            {
                Transform source = New(bone + " Source");
                source.localRotation = quaternion.EulerZXY(math.radians(degrees));
                Bone(bone).gameObject.AddComponent<YaspRotationConstraint>().Sources.Add(new ConstraintSource(source));
                return source;
            }
        }

        // The same vertices where they are now, without weights, like a baked mesh.
        private protected SkinSample Baked(SkinSample skin, BodyBones bones)
        {
            var world = new Vector3[skin.Vertices.Length];
            for (int v = 0; v < world.Length; v++)
            {
                Transform bone = skin.Bones[skin.Influences[skin.FirstInfluence[v]].Bone];
                world[v] = math.transform(math.mul(bone.localToWorldMatrix, skin.BindPoses[skin.Influences[skin.FirstInfluence[v]].Bone]), skin.Vertices[v]);
            }
            return SkinSample.FromWorld("Baked", world, BodyMeasure.Lines(bones), BodyMeasure.ReachOf(bones));
        }

        private Vector3 Place(string bone) => Bone(bone).position;

        private void Tube(string bone, string end, float radius, System.Action<string, Vector3> add) => Ring(bone, Place(bone), Place(end), radius, add);

        private static void Ring(string bone, Vector3 from, Vector3 to, float radius, System.Action<string, Vector3> add)
        {
            Vector3 along = to - from;
            Vector3 u = Vector3.Cross(along, Mathf.Abs(along.normalized.y) < 0.9f ? Vector3.up : Vector3.right).normalized, v = Vector3.Cross(along.normalized, u);
            for (int step = 0; step <= 20; step++)
                for (int i = 0; i < 24; i++)
                {
                    float angle = i * Mathf.PI * 2f / 24f;
                    add(bone, from + along * (step / 20f) + (u * Mathf.Cos(angle) + v * Mathf.Sin(angle)) * radius);
                }
        }

        // Flat in front and behind, round at the sides.
        private void Box(string bone, float bottom, float top, float halfWidth, float halfDepth, System.Action<string, Vector3> add)
        {
            for (float y = bottom; y <= top + 1e-4f; y += 0.01f)
            {
                for (float x = -halfWidth; x <= halfWidth + 1e-4f; x += 0.01f)
                {
                    add(bone, new Vector3(x, y, kDepthMiddle + halfDepth));
                    add(bone, new Vector3(x, y, kDepthMiddle - halfDepth));
                }
                for (int i = 0; i <= 8; i++)
                {
                    float angle = Mathf.PI / 2f - i * Mathf.PI / 8f;
                    add(bone, new Vector3(halfWidth + Mathf.Cos(angle) * halfDepth, y, kDepthMiddle + Mathf.Sin(angle) * halfDepth));
                    add(bone, new Vector3(-halfWidth - Mathf.Cos(angle) * halfDepth, y, kDepthMiddle + Mathf.Sin(angle) * halfDepth));
                }
            }
        }

        // Where a shape of Body Setup is in the world: its middle, the direction of its axis and its radius.
        private protected static (Vector3 Center, Vector3 Axis, float Radius, float Height) World(Transform bone, in BodyShape shape)
        {
            var frame = new PlacedFrame(bone, shape.Position, shape.RotationDegrees);
            return (frame.Position, frame.Rotation * Vector3.up, shape.Radius * frame.Scale, shape.Height * frame.Scale);
        }
    }
}
