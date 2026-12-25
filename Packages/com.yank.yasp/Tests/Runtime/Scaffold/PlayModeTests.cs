using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace YanK.Yasp.Tests
{
    public class PlayModeTests
    {
        [UnityTest]
        public IEnumerator FramesAdvance()
        {
            Assert.IsTrue(Application.isPlaying);
            int first = Time.frameCount;
            yield return null;
            Assert.Greater(Time.frameCount, first);
        }
    }
}
