using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace YanK.Yasp.Editor.Tests.Manager
{
    // The Body tab with real meshes, Avatars and undo. Only in Unity.
    public class BodySetupSceneTests : BodyFixture
    {
        private readonly Choice[] _wanted = new Choice[BodyParts.Count];
        private readonly Choice[] _global = new Choice[BodyParts.Count];
        private SkinnedMeshRenderer _renderer;
        private YaspManager _window;
        private TestMotionKind _motion;
        private bool _showHints;

        [SetUp]
        public void Create()
        {
            for (int i = 0; i < BodyParts.Count; i++) _wanted[i] = _global[i] = Choice.Unset;
            BuildCharacter();
            _renderer = Renderer(Skin(), "Body");
            _motion = PreviewOptions.Motion;
            _showHints = UserOptions.ShowSetupHints;
            UserOptions.ShowSetupHints = true;
            PreviewOptions.Motion = TestMotionKind.None;
            Undo.ClearAll();
        }

        [TearDown]
        public void Forget()
        {
            CharacterPreview.instance.Stop();
            if (_window != null) Object.DestroyImmediate(_window);
            PreviewOptions.Motion = _motion;
            UserOptions.ShowSetupHints = _showHints;
            Undo.ClearAll();
        }

        [Test]
        public void PlaceIsOneStepToUndo()
        {
            BodySetupActions.Apply(Rows());
            Assert.AreEqual(BodyParts.Count, Colliders().Length);
            Assert.AreEqual(UiText.PlaceUndo, Undo.GetCurrentGroupName());
            Undo.PerformUndo();
            Assert.AreEqual(0, Colliders().Length);
            Undo.PerformRedo();
            Assert.AreEqual(BodyParts.Count, Colliders().Length);
            Assert.IsTrue(Rows().All(row => row.State == PartState.Placed));
            Assert.AreEqual(6, Colliders().Count(collider => collider.IsGlobal));
        }

        [Test]
        public void ResetAndRemoveAreOneStepEach()
        {
            BodySetupActions.Apply(Rows());
            YaspCollider head = Rows()[(int)BodyPart.Head].Collider, hand = Rows()[(int)BodyPart.LeftHand].Collider;
            Undo.RecordObjects(new Object[] { head, hand }, "Change");
            head.Radius *= 2f;
            hand.Position += Vector3.one * 0.05f;
            Undo.IncrementCurrentGroup();

            BodySetupActions.Reset(Rows());
            Assert.IsTrue(Rows().All(row => row.State == PartState.Placed));
            Undo.PerformUndo();
            Assert.AreEqual(PartState.Adjusted, Rows()[(int)BodyPart.Head].State);
            Assert.AreEqual(PartState.Adjusted, Rows()[(int)BodyPart.LeftHand].State);

            _wanted[(int)BodyPart.Head] = _wanted[(int)BodyPart.Chest] = Choice.Off;
            BodySetupActions.Apply(Rows());
            Assert.AreEqual(BodyParts.Count - 2, Colliders().Length);
            Undo.PerformUndo();
            Assert.AreEqual(BodyParts.Count, Colliders().Length);
        }

        [Test]
        public void GlobalCanBeSwitchedAndUndone()
        {
            BodySetupActions.Apply(Rows());
            PartRow head = Rows()[(int)BodyPart.Head];
            BodySetupActions.SetGlobal(head, true);
            Assert.IsTrue(head.Collider.IsGlobal);
            Undo.PerformUndo();
            Assert.IsFalse(head.Collider.IsGlobal);
        }

        // After Place, until a chain has them in its list. Only while there is a chain.
        [Test]
        public void TheNoticeSaysWhichCollidersNoChainUses()
        {
            BodyPage page = OpenBody();
            BodySetupActions.Apply(page.Rows);
            page.Refresh();
            YaspNotice notice = _window.Notice;
            Assert.IsNull(notice.Text, "There is no chain.");

            YaspChain[] chains = { NewStrand("Hair L"), NewStrand("Hair R") };
            page.Refresh();
            Assert.AreEqual("7 colliders aren't used yet", notice.Text);
            Assert.AreEqual(UiText.AddToChains, notice.Action);
            CollectionAssert.AreEqual(new[] { UiText.AllChains, null, "Hair L", "Hair R" }, page.ChainChoices().Select(choice => choice.Name));

            // The menu leaves the notice open, for the case that nothing is chosen.
            notice.Click();
            Assert.AreEqual("7 colliders aren't used yet", notice.Text);
            page.ChainChoices()[0].Do();
            foreach (YaspChain chain in chains) Assert.AreEqual(7, chain.Colliders.Count);
            Assert.IsNull(notice.Text);
            Undo.PerformUndo();
            foreach (YaspChain chain in chains) Assert.AreEqual(0, chain.Colliders.Count);
            page.Refresh();
            Assert.AreEqual("7 colliders aren't used yet", notice.Text);

            // Unchecked: Place would remove it.
            BodySetupMemory.instance.For(_root).Wanted[(int)BodyPart.Head] = Choice.Off;
            page.Refresh();
            Assert.AreEqual("6 colliders aren't used yet", notice.Text);
            notice.Close();
            page.Refresh();
            Assert.IsNull(notice.Text);
            _window.SetRootObject(_root);
            Assert.AreEqual("6 colliders aren't used yet", notice.Text, "It was closed for the root object before.");
            UserOptions.ShowSetupHints = false;
            page.Refresh();
            Assert.IsNull(notice.Text);
        }

        // Also when the clothes with the chain are switched off now, as they are missing the collider when they are switched on again.
        [Test]
        public void RemovingSaysThatAChainHasTheCollider([Values] bool isActive)
        {
            BodyPage page = OpenBody();
            BodySetupActions.Apply(page.Rows);
            page.Refresh();
            YaspChain skirt = NewLine(Bone("Hips"), "Skirt", "Skirt End")[0].gameObject.AddComponent<YaspChain>();
            skirt.Colliders = new[] { page.Rows[(int)BodyPart.LeftThigh].Collider };
            skirt.gameObject.SetActive(isActive);
            page.Refresh();
            CollectionAssert.IsEmpty(page.Query<HelpBox>().ToList());

            BodySetupMemory.instance.For(_root).Wanted[(int)BodyPart.LeftThigh] = Choice.Off;
            page.Refresh();
            CollectionAssert.AreEqual(new[] { UiText.StaysInLists(1) }, page.Query<HelpBox>().ToList().Select(box => box.text));
        }

        // Read/Write on, with weights and blendshapes: the same as the plain samples.
        [Test]
        public void ReadsTheWeights()
        {
            BodyShape[] expected = BodyMeasure.Measure(Bones(), new[] { Skin() });
            BodyShape[] read = Measure(out List<(SkinnedMeshRenderer, SkinSample Sample)> samples);
            Assert.IsNotNull(samples.Single().Sample.BindPoses);
            foreach (BodyPart part in BodyParts.All) Assert.IsTrue(expected[(int)part].Matches(Fill(read[(int)part])), part.ToString());
        }

        // Read/Write off: the mesh as it is shown, without weights. Also when the character is scaled: the mesh gets smaller with it,
        // so the colliders on its bones stay the same.
        [Test]
        public void MeshesWithoutReadWriteAreBaked([Values(1f, 0.5f)] float scale)
        {
            BodyShape[] expected = BodyMeasure.Measure(Bones(), new[] { Skin() });
            _root.localScale = Vector3.one * scale;
            _renderer.sharedMesh.UploadMeshData(true);
            Assert.IsFalse(_renderer.sharedMesh.isReadable);
            BodyShape[] baked = Measure(out List<(SkinnedMeshRenderer, SkinSample Sample)> samples);
            Assert.IsNull(samples.Single().Sample.BindPoses);
            foreach (BodyPart part in BodyParts.All)
            {
                Assert.IsTrue(baked[(int)part].IsMeasured, part.ToString());
                Assert.AreEqual(expected[(int)part].Radius, baked[(int)part].Radius, expected[(int)part].Radius * 0.1f, part.ToString());
            }
        }

        // Constraints bend the body during the preview. The sizes and places in the window stay the ones of the scene, so that Place and
        // Reset All write those. Also for a mesh without Read/Write, which is measured as it is shown.
        [Test]
        public void ThePreviewDoesNotChangeTheShapes([Values] bool isReadable)
        {
            if (!isReadable) _renderer.sharedMesh.UploadMeshData(true);
            BendDuringThePreview();
            BodyPage page = OpenBody();
            BodyShape[] expected = page.Rows.Select(row => row.Shape).ToArray();
            Assert.IsTrue(expected.All(shape => shape.IsMeasured));

            _window.Preview.SwitchPreview();
            for (int i = 0; i < 10; i++) CharacterPreview.instance.Advance(1f / 60f);
            Quaternion turned = Bone("Spine").localRotation;
            Assert.Greater(Quaternion.Angle(Quaternion.identity, turned), 10f, "The preview doesn't move it.");
            int session = CharacterPreview.instance.Session;
            page.Refresh();
            AssertShapes(expected, page, "during the preview");
            Assert.IsTrue(CharacterPreview.instance.IsOn);
            Assert.AreEqual(session, CharacterPreview.instance.Session);
            Assert.Less(Quaternion.Angle(turned, Bone("Spine").localRotation), 0.1f, "It doesn't show the preview any more.");

            BodySetupActions.Apply(page.Rows);
            CharacterPreview.instance.Stop();
            page.Refresh();
            AssertShapes(expected, page, "after the preview");
            Assert.IsTrue(page.Rows.All(row => row.State == PartState.Placed));
        }

        // The window reads the scene again a moment after every change of it. If reading counted as one, it would never stop during the
        // preview.
        [UnityTest]
        public IEnumerator ReadingDuringThePreviewIsNoChangeOfTheScene()
        {
            const int kFrames = 20;
            _renderer.sharedMesh.UploadMeshData(true);
            BendDuringThePreview();
            BodyPage page = OpenBody();
            _window.Preview.SwitchPreview();
            // Unity can tell what was changed before up to half a second later.
            double start = EditorApplication.timeSinceStartup;
            while (EditorApplication.timeSinceStartup - start < 1.0) yield return null;
            int changes = 0;
            void OnHierarchyChanged() => changes++;
            void OnChangesPublished(ref ObjectChangeEventStream stream) => changes++;
            EditorApplication.hierarchyChanged += OnHierarchyChanged;
            ObjectChangeEvents.changesPublished += OnChangesPublished;
            try
            {
                for (int i = 0; i < kFrames; i++) yield return null;
                int alone = changes;
                for (int i = 0; i < kFrames; i++)
                {
                    page.Refresh();
                    yield return null;
                }
                Assert.LessOrEqual(changes - alone, alone, "Changes in as many frames with and without reading.");
                Assert.IsTrue(CharacterPreview.instance.IsOn);
            }
            finally
            {
                EditorApplication.hierarchyChanged -= OnHierarchyChanged;
                ObjectChangeEvents.changesPublished -= OnChangesPublished;
            }
        }

        // Shape keys that make the body thicker make the colliders thicker. Half the weight, half as much.
        [TestCase(100f, 0.02f)]
        [TestCase(50f, 0.01f)]
        public void BlendshapesCount(float weight, float thicker)
        {
            AddThickerThighs();
            _renderer.SetBlendShapeWeight(0, weight);
            BodyShape thigh = Measure(out _)[(int)BodyPart.LeftThigh];
            Assert.AreEqual(kThigh + thicker, World(Bone("Left Thigh"), thigh).Radius, 0.002f);
        }

        // The page only reads the meshes again when they are different. The one that the user chose counts too when it isn't below the root
        // object, for example when that is only the armature.
        [Test]
        public void AMeshOutsideOfTheRootObjectIsReadAgain()
        {
            AddThickerThighs();
            _renderer.transform.SetParent(null, true);
            BodyPage page = OpenBody();
            BodySetupMemory.instance.For(_root).BodyMesh = _renderer;
            page.Refresh();
            float Radius() => World(Bone("Left Thigh"), page.Rows[(int)BodyPart.LeftThigh].Shape).Radius;
            Assert.AreEqual(kThigh, Radius(), 0.002f);
            _renderer.SetBlendShapeWeight(0, 100f);
            page.Refresh();
            Assert.AreEqual(kThigh + 0.02f, Radius(), 0.002f);

            // Another mesh without the blendshape.
            Mesh plain = Track(Object.Instantiate(_renderer.sharedMesh));
            plain.ClearBlendShapes();
            _renderer.sharedMesh = plain;
            page.Refresh();
            Assert.AreEqual(kThigh, Radius(), 0.002f);
        }

        // A blendshape that makes the thighs 2 cm thicker.
        private void AddThickerThighs()
        {
            Mesh mesh = _renderer.sharedMesh;
            Vector3[] deltas = new Vector3[mesh.vertexCount], vertices = mesh.vertices;
            BoneWeight[] weights = mesh.boneWeights;
            for (int v = 0; v < deltas.Length; v++)
            {
                Transform bone = _renderer.bones[weights[v].boneIndex0];
                if (!bone.name.EndsWith("Thigh")) continue;
                Vector3 from = bone.position, to = bone.GetChild(0).position, point = _root.TransformPoint(vertices[v]);
                Vector3 closest = from + (to - from) * Vector3.Dot(point - from, to - from) / (to - from).sqrMagnitude;
                deltas[v] = _root.InverseTransformVector((point - closest).normalized * 0.02f);
            }
            mesh.AddBlendShapeFrame("Thicker", 100f, deltas, null, null);
        }

        // The Avatar says which bones they are, whatever their names. Also while the Animator is switched off.
        [Test]
        public void HumanoidsUseTheirAvatar([Values] bool isEnabled)
        {
            var names = new Dictionary<Transform, string>();
            foreach (KeyValuePair<string, Transform> bone in _bone) names.Add(bone.Value, bone.Key);
            var human = new List<HumanBone>();
            void Map(string bone, HumanBodyBones humanBone) => human.Add(new HumanBone
            {
                boneName = "B" + bone.GetHashCode(), humanName = HumanTrait.BoneName[(int)humanBone], limit = new HumanLimit { useDefaultValues = true }
            });
            Map("Hips", HumanBodyBones.Hips);
            Map("Spine", HumanBodyBones.Spine);
            Map("Chest", HumanBodyBones.Chest);
            Map("Neck", HumanBodyBones.Neck);
            Map("Head", HumanBodyBones.Head);
            foreach (string side in new[] { "Left", "Right" })
            {
                Map(side + " Upper Arm", side == "Left" ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                Map(side + " Forearm", side == "Left" ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                Map(side + " Hand", side == "Left" ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                Map(side + " Thigh", side == "Left" ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                Map(side + " Calf", side == "Left" ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                Map(side + " Foot", side == "Left" ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            }
            // Names that no guess finds.
            foreach (KeyValuePair<Transform, string> bone in names) bone.Key.name = "B" + bone.Value.GetHashCode();
            var skeleton = _root.GetComponentsInChildren<Transform>(true)
                .Select(t => new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale }).ToArray();
            Avatar avatar = Track(AvatarBuilder.BuildHumanAvatar(_root.gameObject, new HumanDescription { human = human.ToArray(), skeleton = skeleton }));
            Assert.IsTrue(avatar.isValid && avatar.isHuman);
            var animator = _root.gameObject.AddComponent<Animator>();
            animator.avatar = avatar;
            animator.Rebind();
            animator.enabled = isEnabled;

            BodyBones bones = BodyBones.Find(_root, false);
            Assert.IsTrue(bones.IsHumanoid);
            foreach (BodyPart part in BodyParts.All) Assert.AreSame(Bone(ObjectNamesOf(part)), bones[part], part.ToString());
            Assert.AreSame(Bone("Left Foot"), bones[Landmark.LeftFoot]);
        }

        // A mesh can have the name of a bone.
        [Test]
        public void MeshesAreNoBones()
        {
            _renderer.name = "Head";
            _renderer.transform.SetSiblingIndex(0);
            Assert.AreSame(Bone("Head"), Bones()[BodyPart.Head]);
        }

        [Test]
        public void TheCharacterOfTheSelection()
        {
            Assert.AreSame(_root, YaspManager.CharacterOf(Bone("Left Hand")));
            _root.gameObject.AddComponent<Animator>();
            Assert.AreSame(_root, YaspManager.CharacterOf(Bone("Left Hand")));
            Assert.IsNull(YaspManager.CharacterOf(null));
        }

        private YaspChain NewStrand(string name) => NewLine(Bone("Head"), name, name + " End")[0].gameObject.AddComponent<YaspChain>();

        // Without being shown.
        private BodyPage OpenBody()
        {
            _window = ScriptableObject.CreateInstance<YaspManager>();
            _window.CreateGUI();
            _window.SetRootObject(_root);
            _window.ShowPage<BodyPage>();
            return _window.Page<BodyPage>();
        }

        private void AssertShapes(BodyShape[] expected, BodyPage page, string when)
        {
            foreach (PartRow row in page.Rows) Assert.IsTrue(row.Shape.Matches(Fill(expected[(int)row.Part])), $"{row.Part} {when}");
        }

        private BodyShape[] Measure(out List<(SkinnedMeshRenderer, SkinSample Sample)> samples)
        {
            BodyBones bones = Bones();
            samples = SkinReader.Read(bones, null);
            return BodyMeasure.Measure(bones, samples.Select(s => s.Sample).ToList());
        }

        private YaspCollider Fill(in BodyShape shape)
        {
            var collider = New("Shape").gameObject.AddComponent<YaspCollider>();
            shape.WriteTo(collider);
            return collider;
        }

        private List<PartRow> Rows()
        {
            BodyBones bones = Bones();
            List<SkinSample> samples = SkinReader.Read(bones, null).Select(s => s.Sample).ToList();
            return PartRows.Build(bones, BodyMeasure.Measure(bones, samples), Colliders(), _wanted, _global);
        }

        private YaspCollider[] Colliders() => _root.GetComponentsInChildren<YaspCollider>(true);

        // A real mesh with the vertices of the sample, each following one bone.
        private SkinnedMeshRenderer Renderer(SkinSample skin, string name)
        {
            var mesh = Track(new Mesh { name = name });
            mesh.vertices = skin.Vertices;
            mesh.SetIndices(Enumerable.Range(0, skin.Vertices.Length).ToArray(), MeshTopology.Points, 0);
            mesh.boneWeights = Enumerable.Range(0, skin.Vertices.Length)
                .Select(v => new BoneWeight { boneIndex0 = skin.Influences[skin.FirstInfluence[v]].Bone, weight0 = 1f }).ToArray();
            mesh.bindposes = skin.BindPoses.Select(pose => (Matrix4x4)pose).ToArray();
            var renderer = New(name, _root).gameObject.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.bones = skin.Bones;
            renderer.rootBone = Bone("Hips");
            return renderer;
        }
    }
}
