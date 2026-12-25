using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using YanK.Yasp.Editor.Tests.Components;

namespace YanK.Yasp.Editor.Tests.Manager
{
    // Finding the bones of characters that aren't Humanoids by their names. Runs outside of Unity too.
    public class BoneNamesTests : SceneFixture
    {
        [TestCase("mixamorig:LeftUpLeg", ExpectedResult = "mixamorig left up leg")]
        [TestCase("J_Bip_L_UpperArm", ExpectedResult = "j bip l upper arm")]
        [TestCase("upper_arm.L", ExpectedResult = "upper arm l")]
        [TestCase("Bip001 R Forearm", ExpectedResult = "bip r forearm")]
        [TestCase("LUpperArm", ExpectedResult = "l upper arm")]
        [TestCase("HeadTop_End", ExpectedResult = "head top end")]
        [TestCase("Spine2", ExpectedResult = "spine")]
        public string SplitsNamesIntoWords(string name) => string.Join(" ", BoneNames.Words(name));

        // The bones that the parts should get, in the order of BodyPart, without the hips. ~ is a space.
        [TestCase("Mixamo", "mixamorig:Head mixamorig:Spine2 mixamorig:LeftArm mixamorig:RightArm mixamorig:LeftForeArm mixamorig:RightForeArm mixamorig:LeftHand mixamorig:RightHand mixamorig:LeftUpLeg mixamorig:RightUpLeg mixamorig:LeftLeg mixamorig:RightLeg")]
        [TestCase("Biped", "Bip001~Head Bip001~Spine1 Bip001~L~UpperArm Bip001~R~UpperArm Bip001~L~Forearm Bip001~R~Forearm Bip001~L~Hand Bip001~R~Hand Bip001~L~Thigh Bip001~R~Thigh Bip001~L~Calf Bip001~R~Calf")]
        [TestCase("Vrm", "J_Bip_C_Head J_Bip_C_Chest J_Bip_L_UpperArm J_Bip_R_UpperArm J_Bip_L_LowerArm J_Bip_R_LowerArm J_Bip_L_Hand J_Bip_R_Hand J_Bip_L_UpperLeg J_Bip_R_UpperLeg J_Bip_L_LowerLeg J_Bip_R_LowerLeg")]
        [TestCase("Short", "Head Chest Arm_L Arm_R Elbow_L Elbow_R Wrist_L Wrist_R Leg_L Leg_R Knee_L Knee_R")]
        public void FindsTheBones(string rig, string expected)
        {
            Transform root = Rig(rig, out string hips);
            BodyBones bones = BodyBones.Find(root, true);
            string[] names = expected.Split(' ').Select(n => n.Replace('~', ' ')).ToArray();
            var found = new List<string> { bones[BodyPart.Head]?.name, bones[BodyPart.Chest]?.name };
            found.AddRange(BodyParts.All.Skip(3).Select(part => bones[part]?.name));
            CollectionAssert.AreEqual(names, found);
            Assert.AreEqual(hips, bones[BodyPart.Hips]?.name);
            Assert.IsNotNull(bones[Landmark.LeftFoot]);
            Assert.IsNotNull(bones[Landmark.RightFoot]);
            Assert.AreNotSame(bones[Landmark.LeftFoot], bones[Landmark.RightFoot]);
        }

        // Only what the user chose, without guessing.
        [Test]
        public void GuessingCanBeSwitchedOff()
        {
            Transform root = Rig("Mixamo", out _);
            Assert.IsTrue(BodyParts.All.All(part => BodyBones.Find(root, false)[part] == null));
            var chosen = new Transform[BodyParts.Count];
            chosen[(int)BodyPart.LeftHand] = root.GetComponentsInChildren<Transform>(true).First(t => t.name == "mixamorig:RightHand");
            BodyBones bones = BodyBones.Find(root, false, chosen);
            Assert.AreEqual("mixamorig:RightHand", bones[BodyPart.LeftHand].name);
            // What the user chose wins over a guess too.
            Assert.AreEqual("mixamorig:RightHand", BodyBones.Find(root, true, chosen)[BodyPart.LeftHand].name);
        }

        private Transform Rig(string rig, out string hips)
        {
            string text;
            switch (rig)
            {
                case "Mixamo":
                    hips = "mixamorig:Hips";
                    text = "mixamorig:Hips > mixamorig:Spine > mixamorig:Spine1 > mixamorig:Spine2 > mixamorig:Neck > mixamorig:Head > mixamorig:HeadTop_End; " +
                           "mixamorig:Spine2 > mixamorig:$Shoulder > mixamorig:$Arm > mixamorig:$ForeArm > mixamorig:$Hand > mixamorig:$HandIndex1; " +
                           "mixamorig:Hips > mixamorig:$UpLeg > mixamorig:$Leg > mixamorig:$Foot > mixamorig:$ToeBase";
                    return Build(text, "Left", "Right");
                case "Biped":
                    hips = "Bip001 Pelvis";
                    text = "Bip001 > Bip001 Pelvis > Bip001 Spine > Bip001 Spine1 > Bip001 Neck > Bip001 Head; " +
                           "Bip001 Neck > Bip001 $ Clavicle > Bip001 $ UpperArm > Bip001 $ Forearm > Bip001 $ Hand > Bip001 $ Finger0; " +
                           "Bip001 Pelvis > Bip001 $ Thigh > Bip001 $ Calf > Bip001 $ Foot > Bip001 $ Toe0";
                    return Build(text, "L", "R");
                case "Vrm":
                    hips = "J_Bip_C_Hips";
                    text = "Root > J_Bip_C_Hips > J_Bip_C_Spine > J_Bip_C_Chest > J_Bip_C_UpperChest > J_Bip_C_Neck > J_Bip_C_Head > J_Adj_C_FaceEye; " +
                           "J_Bip_C_UpperChest > J_Bip_$_Shoulder > J_Bip_$_UpperArm > J_Bip_$_LowerArm > J_Bip_$_Hand > J_Bip_$_Index1; " +
                           "J_Bip_C_UpperChest > J_Sec_$_Bust1; J_Bip_C_Hips > J_Bip_$_UpperLeg > J_Bip_$_LowerLeg > J_Bip_$_Foot > J_Bip_$_ToeBase; " +
                           "J_Bip_C_Head > J_Sec_Hair1_01 > J_Sec_Hair2_01";
                    return Build(text, "L", "R");
                default:
                    hips = "Hips";
                    text = "Armature > Hips > Spine > Chest > Neck > Head; Chest > Shoulder_$ > Arm_$ > Elbow_$ > Wrist_$ > Thumb1_$; " +
                           "Hips > Leg_$ > Knee_$ > Ankle_$ > Toe_$; Hips > Skirt_$ > Skirt2_$";
                    return Build(text, "L", "R");
            }
        }

        // Lines are separated by ";", parents and children by ">". $ is the side.
        private Transform Build(string text, string left, string right)
        {
            Transform character = New("Character");
            var bones = new Dictionary<string, Transform>();
            foreach (string side in new[] { left, right })
                foreach (string line in text.Split(';'))
                {
                    Transform parent = character;
                    foreach (string part in line.Split('>'))
                    {
                        string name = part.Trim().Replace("$", side);
                        if (!bones.TryGetValue(name, out Transform bone)) bones.Add(name, bone = New(name, parent));
                        parent = bone;
                    }
                }
            return character;
        }
    }
}
