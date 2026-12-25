using System.Collections.Generic;
using UnityEngine;

namespace YanK.Yasp.Editor
{
    // Changes a setting at one place along the chain only, through the key of its curve there. Every place where the chain reads the
    // curve gets a key first, with what the curve is there now, so that nothing else changes. Switches the curve on.
    internal static class CurveKeys
    {
        // Closer places are the same.
        private const float kSamePlace = 1e-4f;

        // Below this, the value counts as 0, and no key can change what the setting is.
        private const float kNoValue = 1e-6f;

        // Places: where the chain reads the curve, from ChainShape.CurvePositions. Place: where the setting becomes result. A value of 0
        // becomes result, with 1 at the place and 0 everywhere else, so that the rest stays at 0.
        public static CurveValue Set(in CurveValue setting, IReadOnlyList<float> places, float place, float result)
        {
            AnimationCurve old = setting.UseCurve ? setting.Curve : null;
            bool hasCurve = old != null && old.length > 0;
            var keys = new List<Keyframe>(hasCurve ? old.keys : new Keyframe[0]);
            for (int i = 0; i < places.Count; i++) AddKey(keys, places[i], hasCurve ? old.Evaluate(places[i]) : 1f);
            AddKey(keys, place, hasCurve ? old.Evaluate(place) : 1f);

            float value = setting.Value;
            if (Mathf.Abs(value) < kNoValue)
            {
                value = result;
                for (int i = 0; i < keys.Count; i++) keys[i] = WithValue(keys[i], 0f);
                Change(keys, place, 1f);
            }
            else Change(keys, place, result / value);

            var curve = new AnimationCurve(keys.ToArray());
            if (old != null)
            {
                curve.preWrapMode = old.preWrapMode;
                curve.postWrapMode = old.postWrapMode;
            }
            return new CurveValue(value, curve);
        }

        // Where the bone is on the curve of a setting: Joint for the radius, which also reads it at EndOfBone, and Bone for the others.
        // Only the places that the setting is read at.
        public static float[] Places(CurvePosition[] positions, bool[] turns, bool isRadius)
        {
            var places = new List<float>();
            for (int i = 0; i < positions.Length; i++)
            {
                if (isRadius) AddPlace(places, positions[i].Joint);
                if (turns[i]) AddPlace(places, isRadius ? positions[i].EndOfBone : positions[i].Bone);
            }
            return places.ToArray();
        }

        // -1 if there is no key there.
        public static int Find(IReadOnlyList<Keyframe> keys, float place)
        {
            for (int i = 0; i < keys.Count; i++)
                if (Mathf.Abs(keys[i].time - place) < kSamePlace) return i;
            return -1;
        }

        private static void AddKey(List<Keyframe> keys, float place, float value)
        {
            if (Find(keys, place) >= 0) return;
            int at = keys.FindIndex(key => key.time > place);
            keys.Insert(at < 0 ? keys.Count : at, new Keyframe(place, value));
        }

        private static void AddPlace(List<float> places, float place)
        {
            foreach (float other in places)
                if (Mathf.Abs(other - place) < kSamePlace) return;
            places.Add(place);
        }

        private static void Change(List<Keyframe> keys, float place, float value)
        {
            int index = Find(keys, place);
            keys[index] = WithValue(keys[index], value);
        }

        private static Keyframe WithValue(Keyframe key, float value)
        {
            key.value = value;
            return key;
        }
    }
}
