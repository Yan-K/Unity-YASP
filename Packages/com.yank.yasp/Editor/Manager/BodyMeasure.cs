using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp.Editor
{
    // Where each part of the body gets its collider. Lengths come from the bones and thickness from the vertices that follow them.
    // Parts without enough vertices get the thickness of a usual body of the same height.
    //
    // Points are offsets in the world from the bone of their part, with the bone turned as it is now. Vertices are taken from the
    // mesh as it was made, in the space of their bone, so the pose doesn't change the result. Left and right get the same size.
    internal sealed class BodyMeasure
    {
        // Fewer points than this don't say enough.
        internal const int kFewest = 16;

        // Parts of the height of a usual person. Lengths of the bones, which find the height:
        private const float kUpperArm = 0.186f, kForearm = 0.146f, kThigh = 0.245f, kCalf = 0.246f, kHipsToHead = 0.34f;

        // and sizes for parts without vertices.
        private const float kHandLength = 0.108f, kShoulders = 0.259f, kHips = 0.191f, kHeadAbove = 0.05f;

        // Points are thinned to one in each cube of this part of the height, so that busy places like eyes don't count more.
        private const float kCell = 1f / 160f;

        // Vertices of a baked mesh further away than this from all bones are left out.
        private const float kReach = 0.25f;

        // Lines of arms and legs are measured in this many pieces along them and around them.
        private const int kSectors = 8;

        private readonly BodyBones _bones;
        private readonly RestPose _rest;
        private readonly Dictionary<Transform, int> _partOfBone = new Dictionary<Transform, int>();
        private readonly List<float3>[] _points = new List<float3>[BodyParts.Count];
        private readonly BodyShape[] _shapes = new BodyShape[BodyParts.Count];

        // The world radius of each part, for parts that need the size of others.
        private readonly float[] _radius = new float[BodyParts.Count];

        private int _body = -1;

        private BodyMeasure(BodyBones bones, IReadOnlyList<SkinSample> samples)
        {
            _bones = bones;
            Height = HeightOf(bones);
            _rest = new RestPose(samples);
            foreach (BodyPart part in BodyParts.All)
                if (bones[part] != null && !_partOfBone.ContainsKey(bones[part])) _partOfBone.Add(bones[part], (int)part);
            Collect(samples);
        }

        // Standing height in meters, from the lengths of the bones, which the pose doesn't change.
        public float Height { get; }

        public static BodyShape[] Measure(BodyBones bones, IReadOnlyList<SkinSample> samples) => Measure(bones, samples, out _);

        // body: the sample that counts as the skin, which has the most parts. -1 when none has enough vertices.
        public static BodyShape[] Measure(BodyBones bones, IReadOnlyList<SkinSample> samples, out int body)
        {
            var measure = new BodyMeasure(bones, samples ?? new SkinSample[0]);
            measure.Fit();
            body = measure._body;
            return measure._shapes;
        }

        public static float HeightOf(BodyBones bones)
        {
            var guesses = new List<float>();
            foreach (Side side in new[] { Side.Left, Side.Right })
            {
                AddPart(BodyParts.Of(PartKind.UpperArm, side), kUpperArm);
                AddPart(BodyParts.Of(PartKind.Forearm, side), kForearm);
                AddPart(BodyParts.Of(PartKind.Thigh, side), kThigh);
                AddPart(BodyParts.Of(PartKind.Calf, side), kCalf);
            }
            if (bones[BodyPart.Hips] != null && bones[BodyPart.Head] != null)
                Add(bones[BodyPart.Hips], bones[BodyPart.Head], kHipsToHead);
            if (guesses.Count > 0) return Median(guesses);
            // Nothing to go by but the size of the character.
            return bones.Root != null ? 1.6f * math.cmax(math.abs((float3)bones.Root.lossyScale)) : 1.6f;

            void Add(Transform from, Transform to, float part)
            {
                if (from == null || to == null) return;
                float length = (to.position - from.position).magnitude;
                if (length > 1e-6f) guesses.Add(length / part);
            }

            void AddPart(BodyPart limb, float part) => Add(bones[limb], bones.EndOf(limb), part);
        }

        // For meshes without weights: lines along the bones, which each vertex is given to. The feet and the neck take what is theirs, so
        // that the calves and the chest don't.
        public static List<(Transform Bone, Vector3 From, Vector3 To)> Lines(BodyBones bones)
        {
            var lines = new List<(Transform, Vector3, Vector3)>();
            Transform neck = bones[Landmark.Neck];
            foreach (BodyPart part in BodyParts.All)
            {
                Transform bone = bones[part];
                if (bone == null) continue;
                Vector3 from = bone.position, to = from;
                switch (BodyParts.KindOf(part))
                {
                    case PartKind.Head:
                        // Upward, away from the neck.
                        if (neck != null && neck != bone) to = from + (from - neck.position);
                        break;
                    case PartKind.Chest:
                        if (neck != null) to = neck.position;
                        break;
                    case PartKind.Hips:
                        if (bones[BodyPart.LeftThigh] != null && bones[BodyPart.RightThigh] != null)
                            to = (bones[BodyPart.LeftThigh].position + bones[BodyPart.RightThigh].position) / 2f;
                        break;
                    case PartKind.Hand:
                        to = from + (Vector3)HandDirection(bones, part) * (HeightOf(bones) * kHandLength * 0.7f);
                        break;
                    default:
                        Transform end = bones.EndOf(part);
                        if (end != null) to = end.position;
                        break;
                }
                lines.Add((bone, from, to));
            }
            foreach (Landmark landmark in new[] { Landmark.Neck, Landmark.LeftFoot, Landmark.RightFoot })
            {
                Transform bone = bones[landmark];
                if (bone == null || lines.Any(line => line.Item1 == bone)) continue;
                Transform end = landmark == Landmark.Neck ? bones[BodyPart.Head] : bone.childCount > 0 ? bone.GetChild(0) : null;
                lines.Add((bone, bone.position, end != null ? end.position : bone.position));
            }
            return lines;
        }

        public static float ReachOf(BodyBones bones) => HeightOf(bones) * kReach;

        // ---- Points

        private void Collect(IReadOnlyList<SkinSample> samples)
        {
            var found = new List<float3>[samples.Count][];
            for (int i = 0; i < samples.Count; i++) found[i] = PointsOf(samples[i]);

            // The mesh with the most parts is the skin, usually.
            int body = -1, bestParts = 0, bestPoints = 0;
            for (int i = 0; i < samples.Count; i++)
            {
                int parts = found[i].Count(points => points.Count >= kFewest), count = found[i].Sum(points => points.Count);
                if (parts < bestParts || parts == bestParts && count <= bestPoints) continue;
                body = i;
                bestParts = parts;
                bestPoints = count;
            }
            _body = body;

            foreach (BodyPart part in BodyParts.All)
            {
                int p = (int)part, pick = -1;
                for (int i = 0; i < samples.Count && pick < 0; i++)
                    if (samples[i].IsChosen && found[i][p].Count >= kFewest) pick = i;
                // The face has the most blendshapes, and the hair around it none.
                if (pick < 0 && part == BodyPart.Head)
                {
                    int most = 0;
                    for (int i = 0; i < samples.Count; i++)
                    {
                        if (found[i][p].Count < kFewest || samples[i].BlendShapeCount <= most) continue;
                        most = samples[i].BlendShapeCount;
                        pick = i;
                    }
                }
                if (pick < 0 && body >= 0 && found[body][p].Count >= kFewest) pick = body;
                if (pick >= 0) _points[p] = found[pick][p];
                else
                {
                    var all = new List<float3>();
                    for (int i = 0; i < samples.Count; i++) all.AddRange(found[i][p]);
                    if (all.Count >= kFewest) _points[p] = all;
                }
            }
        }

        private List<float3>[] PointsOf(SkinSample sample)
        {
            var points = new List<float3>[BodyParts.Count];
            var cells = new HashSet<int3>[BodyParts.Count];
            for (int p = 0; p < BodyParts.Count; p++)
            {
                points[p] = new List<float3>();
                cells[p] = new HashSet<int3>();
            }
            int[] partOf = sample.Bones.Select(PartOf).ToArray();
            int[] ownBone = BodyParts.All.Select(part => _bones[part] != null ? System.Array.IndexOf(sample.Bones, _bones[part]) : -1).ToArray();
            var toPart = new Dictionary<(int Part, int Bone), float4x4>();
            float cell = Height * kCell;
            var sums = new float[BodyParts.Count];

            for (int v = 0; v < sample.Vertices.Length; v++)
            {
                int start = sample.FirstInfluence[v], end = sample.FirstInfluence[v + 1];
                for (int i = start; i < end; i++)
                {
                    int bone = sample.Influences[i].Bone;
                    if (bone >= 0 && bone < partOf.Length && partOf[bone] >= 0) sums[partOf[bone]] += sample.Influences[i].Weight;
                }
                int part = -1;
                float most = 0.5f;
                for (int p = 0; p < BodyParts.Count; p++)
                {
                    if (sums[p] >= most)
                    {
                        most = sums[p];
                        part = p;
                    }
                    sums[p] = 0f;
                }
                if (part < 0) continue;

                // The bone of this part that the vertex follows most.
                int dominant = -1;
                float heaviest = 0f;
                for (int i = start; i < end; i++)
                {
                    int bone = sample.Influences[i].Bone;
                    if (bone < 0 || bone >= partOf.Length || partOf[bone] != part || sample.Influences[i].Weight <= heaviest) continue;
                    heaviest = sample.Influences[i].Weight;
                    dominant = bone;
                }
                if (!toPart.TryGetValue((part, dominant), out float4x4 matrix))
                    toPart.Add((part, dominant), matrix = ToPart(sample, (BodyPart)part, ownBone[part], dominant));
                float3 offset = math.transform(matrix, sample.Vertices[v]);
                if (!math.all(math.isfinite(offset))) continue;
                if (cells[part].Add((int3)math.floor(offset / cell))) points[part].Add(offset);
            }
            return points;
        }

        // From the vertices of the mesh to offsets from the bone of the part in the world.
        private float4x4 ToPart(SkinSample sample, BodyPart part, int ownBone, int dominant)
        {
            Transform bone = _bones[part];
            if (sample.BindPoses == null) return float4x4.Translate(-(float3)bone.position);
            WorldPose pose = PlacedFrame.Pose(bone);
            if (ownBone >= 0 && ownBone < sample.BindPoses.Length) return math.mul(new float4x4(pose.Linear, float3.zero), sample.BindPoses[ownBone]);
            // The mesh doesn't know the bone of the part, so the vertex goes where its own bone takes it now.
            Transform other = sample.Bones[dominant];
            return math.mul(float4x4.Translate(-(float3)bone.position), math.mul(other.localToWorldMatrix, sample.BindPoses[dominant]));
        }

        // The part that a vertex of this bone belongs to, or -1. Arms, legs and hands take what hangs from them, like twist bones and
        // fingers. Head and hips take only their own bone, and the chest also the bones between it and the neck.
        private int PartOf(Transform bone)
        {
            if (bone == null) return -1;
            for (Transform t = bone; t != null; t = t.parent)
            {
                if (_partOfBone.TryGetValue(t, out int part))
                {
                    if (t == bone) return part;
                    PartKind kind = BodyParts.KindOf((BodyPart)part);
                    if (kind == PartKind.Chest) return _bones[Landmark.Neck] != null && _bones[Landmark.Neck].IsChildOf(bone) ? part : -1;
                    return BodyParts.IsLimb(kind) || kind == PartKind.Hand ? part : -1;
                }
                if (t == _bones[Landmark.Neck] || t == _bones[Landmark.LeftFoot] || t == _bones[Landmark.RightFoot]) return -1;
            }
            return -1;
        }

        // ---- Shapes

        private void Fit()
        {
            foreach (PartKind kind in new[] { PartKind.UpperArm, PartKind.Forearm, PartKind.Thigh, PartKind.Calf }) FitLimbs(kind);
            FitHands();
            FitHead();
            FitBand(BodyPart.Chest);
            FitBand(BodyPart.Hips);
        }

        // A capsule from joint to joint, with the middles of its round ends at the joints.
        private void FitLimbs(PartKind kind)
        {
            BodyPart left = BodyParts.Of(kind, Side.Left), right = BodyParts.Of(kind, Side.Right);
            var measured = new List<float>();
            foreach (BodyPart part in new[] { left, right })
                if (TryAxis(part, out float3 axis, out float length) && Thickness(part, axis, 0f, length, 0.1f, 0.9f, 4, out float r)) measured.Add(r);
            float radius = measured.Count > 0 ? measured.Average() : Height * RadiusRatio(kind);
            foreach (BodyPart part in new[] { left, right })
            {
                _radius[(int)part] = radius;
                if (!TryAxis(part, out float3 axis, out float length)) continue;
                _shapes[(int)part] = BodyShape.FromWorld(_bones[part], ColliderShape.Capsule, axis * (length / 2f), axis, radius, length + radius * 2f, measured.Count > 0);
            }
        }

        private bool TryAxis(BodyPart part, out float3 axis, out float length)
        {
            Transform bone = _bones[part], end = _bones.EndOf(part);
            axis = float3.zero;
            length = 0f;
            if (bone == null || end == null) return false;
            float3 way = end.position - bone.position;
            length = math.length(way);
            if (!(length > 1e-6f)) return false;
            axis = way / length;
            return true;
        }

        // From the wrist to the tips of the fingers.
        private void FitHands()
        {
            var lengths = new List<float>();
            var radii = new List<float>();
            foreach (BodyPart part in new[] { BodyPart.LeftHand, BodyPart.RightHand })
            {
                List<float3> points = _points[(int)part];
                if (_bones[part] == null || points == null) continue;
                float3 axis = HandDirection(_bones, part);
                var along = points.Select(point => math.dot(point, axis)).Where(t => t >= 0f).ToList();
                if (along.Count < kFewest) continue;
                float length = Percentile(along, 0.97f);
                lengths.Add(length);
                if (Thickness(part, axis, 0f, length, 0.05f, 0.6f, 3, out float r)) radii.Add(r);
            }
            bool isMeasured = lengths.Count > 0;
            float handLength = isMeasured ? lengths.Average() : Height * kHandLength;
            float radius = radii.Count > 0 ? radii.Average() : Height * RadiusRatio(PartKind.Hand);
            foreach (BodyPart part in new[] { BodyPart.LeftHand, BodyPart.RightHand })
            {
                if (_bones[part] == null) continue;
                float3 axis = HandDirection(_bones, part);
                _radius[(int)part] = radius;
                _shapes[(int)part] = BodyShape.FromWorld(_bones[part], ColliderShape.Capsule, axis * (handLength / 2f), axis,
                    radius, Mathf.Max(handLength, radius * 2f), isMeasured);
            }
        }

        // Toward the middle finger, otherwise toward the middle of what hangs from the hand, otherwise along the forearm.
        private static float3 HandDirection(BodyBones bones, BodyPart part)
        {
            Transform hand = bones[part], finger = bones.EndOf(part);
            float3 way = finger != null ? (float3)(finger.position - hand.position) : float3.zero;
            if (math.lengthsq(way) < 1e-12f)
                for (int i = 0; i < hand.childCount; i++) way += (float3)(hand.GetChild(i).position - hand.position);
            Transform forearm = bones[BodyParts.Of(PartKind.Forearm, BodyParts.SideOf(part))];
            if (math.lengthsq(way) < 1e-12f && forearm != null) way = hand.position - forearm.position;
            return math.normalizesafe(way, -math.up());
        }

        // The typical distance of the points from a line, measured in pieces along it and around it so that no side counts more.
        private bool Thickness(BodyPart part, float3 axis, float from, float length, float start, float end, int slices, out float radius)
        {
            radius = 0f;
            List<float3> points = _points[(int)part];
            if (points == null || !(length > 0f)) return false;
            // Around the axis, starting at the axis of the bone that is the least like it, so that the pose changes nothing.
            float3x3 linear = PlacedFrame.Pose(_bones[part]).Linear;
            float3 across = new[] { linear.c0, linear.c1, linear.c2 }.Select(c => math.normalizesafe(c)).OrderBy(c => math.abs(math.dot(c, axis))).First();
            float3 u = math.normalizesafe(across - axis * math.dot(across, axis)), v = math.cross(axis, u);
            var cells = new Dictionary<int, List<float>>();
            foreach (float3 point in points)
            {
                float t = (math.dot(point, axis) - from) / length;
                if (t < start || t > end) continue;
                float3 side = point - axis * math.dot(point, axis);
                float angle = math.atan2(math.dot(side, v), math.dot(side, u)) + math.PI;
                int sector = math.min((int)(angle / (2f * math.PI) * kSectors), kSectors - 1);
                int slice = math.min((int)((t - start) / (end - start) * slices), slices - 1);
                int key = slice * kSectors + sector;
                if (!cells.TryGetValue(key, out List<float> distances)) cells.Add(key, distances = new List<float>());
                distances.Add(math.length(side));
            }
            List<float> typical = cells.Values.Where(d => d.Count >= 2).Select(Median).ToList();
            if (typical.Count < slices * kSectors / 4) return false;
            radius = Median(typical);
            return radius > 0f;
        }

        // A ball around the top of the skull. Ears, horns and the neck only change a few directions, which are left out.
        private void FitHead()
        {
            Transform bone = _bones[BodyPart.Head];
            if (bone == null) return;
            Frame(BodyPart.Head, out float3 left, out float3 up, out float3 forward);
            float radius = 0f;
            float3 center = float3.zero;
            List<float3> points = _points[(int)BodyPart.Head];
            bool isMeasured = points != null && FitBall(points, left, up, forward, out radius, out center);
            if (!isMeasured)
            {
                radius = Height * RadiusRatio(PartKind.Head);
                center = up * (Height * kHeadAbove);
            }
            _radius[(int)BodyPart.Head] = radius;
            _shapes[(int)BodyPart.Head] = BodyShape.FromWorld(bone, ColliderShape.Sphere, center, up, radius, radius * 2f, isMeasured);
        }

        private static bool FitBall(List<float3> points, float3 left, float3 up, float3 forward, out float radius, out float3 center)
        {
            var x = points.Select(p => math.abs(math.dot(p, left))).ToList();
            var y = points.Select(p => math.dot(p, up)).ToList();
            var z = points.Select(p => math.dot(p, forward)).ToList();
            float back = Percentile(z, 0.03f), front = Percentile(z, 0.97f);
            radius = (Percentile(x, 0.94f) + (front - back) / 2f) / 2f;
            float cy = Percentile(y, 0.97f) - radius, cz = (front + back) / 2f;
            center = up * cy + forward * cz;
            if (!(radius > 0f)) return false;

            // The outer points in each direction from there. Only above the jaw.
            var directions = new Dictionary<int, List<float3>>();
            for (int i = 0; i < points.Count; i++)
            {
                var d = new float3(math.dot(points[i], left), y[i] - cy, z[i] - cz);
                float distance = math.length(d);
                if (!(distance > 0f)) continue;
                float elevation = math.degrees(math.asin(math.clamp(d.y / distance, -1f, 1f)));
                if (elevation < -20f) continue;
                int ring = elevation < 10f ? 0 : elevation < 40f ? 1 : elevation < 70f ? 2 : 3;
                int sectors = ring == 3 ? 4 : 12;
                int sector = math.min((int)((math.atan2(d.x, d.z) + math.PI) / (2f * math.PI) * sectors), sectors - 1);
                int key = ring * 16 + sector;
                if (!directions.TryGetValue(key, out List<float3> list)) directions.Add(key, list = new List<float3>());
                list.Add(new float3(d.x, y[i], z[i]));
            }
            var outer = new List<float3>();
            foreach (List<float3> list in directions.Values)
            {
                if (list.Count < 2) continue;
                list.Sort((a, b) => math.lengthsq(a - new float3(0f, cy, cz)).CompareTo(math.lengthsq(b - new float3(0f, cy, cz))));
                outer.Add(list[(int)(0.75f * (list.Count - 1))]);
            }

            // The ball that fits them best, with its middle on the middle of the body. The worst ones are left out and it is fitted again.
            float fittedY = cy, fittedZ = cz, fitted = radius;
            bool isFitted = false;
            for (int round = 0; round < 3 && outer.Count >= 6; round++)
            {
                if (!SolveBall(outer, out float by, out float bz, out float br)) break;
                fittedY = by;
                fittedZ = bz;
                fitted = br;
                isFitted = true;
                var misses = outer.Select(p => math.abs(math.length(p - new float3(0f, by, bz)) - br)).ToList();
                float limit = math.max(Median(misses) * 2.5f, br * 0.02f);
                outer = outer.Where((p, i) => misses[i] <= limit).ToList();
            }
            if (isFitted)
            {
                radius = fitted;
                center = up * fittedY + forward * fittedZ;
            }
            return true;
        }

        // x² + y² + z² = 2 cy y + 2 cz z + k, the best fit for all points.
        private static bool SolveBall(List<float3> points, out float y, out float z, out float radius)
        {
            double3x3 a = double3x3.zero;
            double3 b = double3.zero;
            foreach (float3 p in points)
            {
                var row = new double3(2.0 * p.y, 2.0 * p.z, 1.0);
                double value = math.lengthsq((double3)p);
                a += new double3x3(row * row.x, row * row.y, row * row.z);
                b += row * value;
            }
            double3 solved = math.mul(math.inverse(a), b);
            y = (float)solved.x;
            z = (float)solved.y;
            double squared = solved.z + solved.x * solved.x + solved.y * solved.y;
            radius = squared > 0.0 ? (float)math.sqrt(squared) : 0f;
            return math.all(math.isfinite(solved)) && radius > 0f;
        }

        // Chest and hips: a capsule from side to side, as deep as the body. Chest: from shoulder to shoulder, with its top at the
        // shoulders. Hips: from the outside of one thigh to the other, halfway between the hips and the thighs.
        private void FitBand(BodyPart part)
        {
            Transform bone = _bones[part];
            if (bone == null) return;
            Frame(part, out float3 left, out float3 up, out float3 forward);
            PartKind kind = BodyParts.KindOf(part);
            float guess = Height * RadiusRatio(kind), halfWidth, middle;
            if (kind == PartKind.Chest)
            {
                if (TryPair(bone, BodyPart.LeftUpperArm, BodyPart.RightUpperArm, out float3 a, out float3 b))
                {
                    halfWidth = math.abs(math.dot(a - b, left)) / 2f;
                    middle = math.dot(a + b, up) / 2f - guess;
                }
                else
                {
                    halfWidth = Height * kShoulders / 2f;
                    Transform neck = _bones[Landmark.Neck];
                    middle = (neck != null && neck != bone ? math.dot(_rest.Offset(bone, neck), up) : Height * 0.12f) - guess;
                }
            }
            else if (TryPair(bone, BodyPart.LeftThigh, BodyPart.RightThigh, out float3 a, out float3 b))
            {
                halfWidth = math.abs(math.dot(a - b, left)) / 2f + (_radius[(int)BodyPart.LeftThigh] + _radius[(int)BodyPart.RightThigh]) / 2f;
                middle = math.dot(a + b, up) / 4f;
            }
            else
            {
                halfWidth = Height * kHips / 2f;
                middle = -Height * 0.02f;
            }

            float radius = guess, depth = 0f, front = 0f, back = 0f;
            List<float3> points = _points[(int)part];
            bool isMeasured = points != null && Depth(points, left, up, forward, middle, guess, halfWidth * 0.6f, out front, out back);
            if (isMeasured)
            {
                radius = (front - back) / 2f;
                depth = (front + back) / 2f;
                // The top stays at the shoulders.
                if (kind == PartKind.Chest) middle += guess - radius;
            }
            _radius[(int)part] = radius;
            _shapes[(int)part] = BodyShape.FromWorld(bone, ColliderShape.Capsule, up * middle + forward * depth, left, radius,
                math.max(halfWidth * 2f, radius * 2f), isMeasured);
        }

        private bool TryPair(Transform bone, BodyPart leftPart, BodyPart rightPart, out float3 left, out float3 right)
        {
            left = right = float3.zero;
            if (_bones[leftPart] == null || _bones[rightPart] == null) return false;
            left = _rest.Offset(bone, _bones[leftPart]);
            right = _rest.Offset(bone, _bones[rightPart]);
            return true;
        }

        // Front and back of the points in a slice of the body: the typical place of each.
        private static bool Depth(List<float3> points, float3 left, float3 up, float3 forward, float middle, float halfHeight, float halfWidth,
            out float front, out float back)
        {
            front = back = 0f;
            var z = points.Where(p => math.abs(math.dot(p, up) - middle) <= halfHeight && math.abs(math.dot(p, left)) <= halfWidth)
                .Select(p => math.dot(p, forward)).ToList();
            if (z.Count < kFewest) return false;
            float split = (Percentile(z, 0.05f) + Percentile(z, 0.95f)) / 2f;
            List<float> before = z.Where(d => d > split).ToList(), behind = z.Where(d => d <= split).ToList();
            if (before.Count < 4 || behind.Count < 4) return false;
            front = Median(before);
            back = Median(behind);
            return front > back;
        }

        // Directions of the body around a bone, as the character was made: up from the hips to the head, left from the right arm or leg
        // to the left one. Without those, as the character stands now.
        private void Frame(BodyPart part, out float3 left, out float3 up, out float3 forward)
        {
            Transform bone = _bones[part], hips = _bones[BodyPart.Hips], head = _bones[BodyPart.Head];
            Quaternion rootTurn = _bones.Root != null ? _bones.Root.rotation : Quaternion.identity;
            up = hips != null && head != null && hips != head ? math.normalizesafe(_rest.Offset(bone, head) - _rest.Offset(bone, hips)) : float3.zero;
            if (math.lengthsq(up) < 0.5f) up = math.rotate(rootTurn, math.up());
            left = float3.zero;
            foreach (PartKind kind in new[] { PartKind.UpperArm, PartKind.Thigh })
            {
                if (!TryPair(bone, BodyParts.Of(kind, Side.Left), BodyParts.Of(kind, Side.Right), out float3 a, out float3 b)) continue;
                left = a - b;
                break;
            }
            left -= up * math.dot(left, up);
            left = math.lengthsq(left) > 1e-12f ? math.normalize(left) : math.rotate(rootTurn, -math.right());
            forward = math.cross(up, left);
        }

        private static float RadiusRatio(PartKind kind)
        {
            switch (kind)
            {
                case PartKind.Head: return 0.058f;
                case PartKind.Chest: return 0.063f;
                case PartKind.Hips: return 0.066f;
                case PartKind.UpperArm: return 0.026f;
                case PartKind.Forearm: return 0.021f;
                case PartKind.Hand: return 0.024f;
                case PartKind.Thigh: return 0.046f;
                default: return 0.031f;
            }
        }

        private static float Median(List<float> values) => Percentile(values, 0.5f);

        private static float Percentile(List<float> values, float part)
        {
            if (values.Count == 0) return 0f;
            var sorted = new List<float>(values);
            sorted.Sort();
            float place = part * (sorted.Count - 1);
            int below = (int)math.floor(place);
            int above = math.min(below + 1, sorted.Count - 1);
            return math.lerp(sorted[below], sorted[above], place - below);
        }
    }
}
