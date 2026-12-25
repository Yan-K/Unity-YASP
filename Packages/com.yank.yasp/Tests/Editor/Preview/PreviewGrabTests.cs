using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using YanK.Yasp.Core;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Preview
{
    // Grab YASP Chain in the preview. The hair stands up from y = 2.5 to 4.5, one meter for each bone.
    public class PreviewGrabTests : SceneFixture
    {
        private const float kFrame = 1f / 60f;
        private static readonly Vector3 kAside = new Vector3(1f, 4f, 0f);

        private Transform _body;
        private Transform[] _hair;
        private YaspChain _chain;

        private static CharacterPreview Preview => CharacterPreview.instance;

        [SetUp]
        public void NewCharacter()
        {
            _body = New("Body");
            Transform head = New("Head", _body);
            head.localPosition = new Vector3(0f, 1.5f, 0f);
            _hair = NewLine(head, "Hair 1", "Hair 2", "Hair 3");
            _chain = _hair[0].gameObject.AddComponent<YaspChain>();
            _chain.CanBeGrabbed = true;
            _chain.CanBePosed = true;
        }

        [TearDown]
        public void StopPreview()
        {
            Preview.Stop();
            Undo.ClearAll();
            YaspSimulation.ReplaceDriver(null);
        }

        [Test]
        public void ItOnlyWorksWhileThePreviewIsOn()
        {
            Assert.IsNull(Preview.Hands);
            Preview.Show(_body);
            Assert.IsNotNull(Preview.Hands);
            Preview.Stop();
            Assert.IsNull(Preview.Hands);
        }

        [Test]
        public void BonesFollowAndNothingStays()
        {
            LocalPose[] before = System.Array.ConvertAll(_hair, PreviewPoses.Read);
            Preview.Show(_body);
            PlayFrames(1);
            var drag = new ScreenDrag();
            Assert.IsTrue(drag.Begin(Preview.Hands, new Ray(new Vector3(0f, 4.45f, -10f), Vector3.forward), Vector3.forward, 0f, 0.001f));
            drag.Move(new Ray(new Vector3(1f, 3.95f, -10f), Vector3.forward));
            PlayFrames(60);
            Assert.Less(Vector3.Distance(kAside, _hair[2].position), 0.01f);
            Assert.IsFalse(_chain.IsGrabbed, "Only the preview knows.");

            // Built again.
            var ball = New("Ball").gameObject.AddComponent<YaspCollider>();
            ball.transform.position = new Vector3(0f, -10f, 0f);
            _chain.Colliders = new[] { ball };
            PlayFrames(30);
            Assert.IsTrue(drag.Grab.IsHeld);
            Assert.Less(Vector3.Distance(kAside, _hair[2].position), 0.01f);

            drag.End(true);
            Assert.IsTrue(Preview.Hands.IsPosed(_chain));
            Assert.IsFalse(_chain.IsPosed);
            PlayFrames(60);
            ChainGrab grab = Preview.Hands.TryGrab(_hair[2].position, Vector3.zero, 0.1f, 0f, null, out ChainGrab held, out _) ? held : null;
            Assert.IsNotNull(grab);
            Preview.Stop();
            Assert.IsFalse(grab.IsHeld);
            for (int i = 0; i < _hair.Length; i++) Assert.AreEqual(before[i], PreviewPoses.Read(_hair[i]), _hair[i].name);
        }

        [Test]
        public void SwitchingTheChainOffLetsGo()
        {
            Preview.Show(_body);
            PlayFrames(1);
            Assert.IsTrue(Preview.Hands.TryGrab(_hair[2].position, Vector3.zero, 0.1f, 0f, null, out ChainGrab grab, out _));
            PlayFrames(1);
            _chain.enabled = false;
            PlayFrames(1);
            Assert.IsFalse(grab.IsHeld);
        }

        [Test]
        public void ChainsThatCantBeGrabbedAreLeftOut()
        {
            _chain.CanBeGrabbed = false;
            Preview.Show(_body);
            PlayFrames(1);
            Assert.IsFalse(Preview.Hands.HasGrabbable());
            Assert.IsFalse(new ScreenDrag().Begin(Preview.Hands, new Ray(new Vector3(0f, 4.45f, -10f), Vector3.forward), Vector3.forward, 0f, 0.001f));
            _chain.CanBeGrabbed = true;
            Assert.IsTrue(Preview.Hands.HasGrabbable());
        }

        // All Chains of the tool: to feel how a chain moves without changing it first.
        [Test]
        public void AllChainsAlsoTakesThoseThatCantBeGrabbed()
        {
            _chain.CanBeGrabbed = false;
            Preview.Show(_body);
            Preview.Hands.TakesAll = true;
            PlayFrames(1);
            Assert.IsTrue(Preview.Hands.HasGrabbable());
            var drag = new ScreenDrag();
            Assert.IsTrue(drag.Begin(Preview.Hands, new Ray(new Vector3(0f, 4.45f, -10f), Vector3.forward), Vector3.forward, 0f, 0.001f));
            drag.Move(new Ray(new Vector3(1f, 3.95f, -10f), Vector3.forward));
            PlayFrames(60);
            Assert.Less(Vector3.Distance(kAside, _hair[2].position), 0.01f);
            Assert.IsFalse(_chain.CanBeGrabbed);

            ChainGrab grab = drag.Grab;
            Preview.Hands.TakesAll = false;
            PlayFrames(1);
            Assert.IsFalse(grab.IsHeld, "Switched off while it is held:");
            Assert.IsFalse(Preview.Hands.HasGrabbable());
        }

        // Posing still needs Can Be Posed, and a chain that is switched off can't be pulled.
        [Test]
        public void AllChainsOnlyLeavesOutCanBeGrabbed([Values] bool canBePosed)
        {
            _chain.CanBeGrabbed = false;
            _chain.CanBePosed = canBePosed;
            Preview.Show(_body);
            Preview.Hands.TakesAll = true;
            PlayFrames(1);
            Assert.IsTrue(Preview.Hands.TryGrab(_hair[2].position, Vector3.zero, 0.1f, 0f, null, out ChainGrab grab, out _));
            grab.MoveTo(kAside);
            PlayFrames(30);
            Preview.Hands.Release(grab, true);
            Assert.AreEqual(canBePosed, Preview.Hands.IsPosed(_chain));
            _chain.enabled = false;
            PlayFrames(1);
            Assert.IsFalse(Preview.Hands.HasGrabbable());
        }

        // Play Mode, scripts and the hands of the game keep to Can Be Grabbed.
        [Test]
        public void AllChainsIsOnlyForThePreview()
        {
            _chain.CanBeGrabbed = false;
            var driver = new SimulationDriver();
            YaspSimulation.ReplaceDriver(driver);
            driver.Enabled(_chain);
            Preview.Show(_body);
            Preview.Hands.TakesAll = true;
            PlayFrames(1);
            Assert.IsNotNull(Preview.Hands.Grab(_chain, _hair[2], false, _hair[2].position));
            Assert.IsFalse(driver.Hands.TakesAll);
            Assert.IsNull(_chain.Grab(_hair[2], _hair[2].position));
        }

        private static void PlayFrames(int count)
        {
            for (int i = 0; i < count; i++) Preview.Advance(kFrame);
        }
    }
}
