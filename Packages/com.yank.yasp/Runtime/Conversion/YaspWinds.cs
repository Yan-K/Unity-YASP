using System;
using System.Collections.Generic;
using UnityEngine;
using YanK.Yasp.Core;

namespace YanK.Yasp
{
    /// <summary>
    /// What YASP Winds blow at one moment, for <see cref="YaspDescription.SetWinds"/>. It never changes, so read them again when one has moved
    /// or has other settings.
    /// </summary>
    public sealed class YaspWinds
    {
        private readonly SceneWinds _winds = new SceneWinds();

        private YaspWinds(IEnumerable<YaspWind> winds) => _winds.Read(new List<YaspWind>(winds));

        /// <summary>Only on the main thread. Those that are switched off or destroyed don't blow.</summary>
        /// <exception cref="ArgumentNullException">There is no list.</exception>
        public static YaspWinds Read(IEnumerable<YaspWind> winds) => new YaspWinds(winds ?? throw new ArgumentNullException(nameof(winds)));

        /// <summary>All of them together at a point in the world. Works on any thread.</summary>
        public ChainWind At(Vector3 point) => _winds.At(point);
    }
}
