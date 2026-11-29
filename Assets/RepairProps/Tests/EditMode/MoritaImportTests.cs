using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BorderRepair.RepairProps.Tests
{
    // MoritaPatientArt drives the painted Morita's skinned meshes from the surgery joints and quietly falls back to
    // the jointed patient when the import has no skins. The FBX must keep a generic rig: with Rig "None" the same
    // meshes import as plain MeshRenderers without their bones.
    public sealed class MoritaImportTests
    {
        const string Path = "Assets/RepairProps/Surgery/Morita/Resources/Morita/MoritaPatient.fbx";

        [Test]
        public void FittedShoulderPreservesTheJacketsTrianglesAndSkinning()
        {
            var patient = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var jacket = patient.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Single(renderer => renderer.name == "Morita_Body").sharedMesh;
            var fitted = Resources.Load<Mesh>("MoritaSwap/MoritaBodySocket");
            Assert.That(fitted, Is.Not.Null);
            Assert.That(fitted.subMeshCount, Is.EqualTo(jacket.subMeshCount));
            for (int submesh = 0; submesh < jacket.subMeshCount; submesh++)
                CollectionAssert.AreEqual(jacket.GetTriangles(submesh), fitted.GetTriangles(submesh),
                    "Trimming faces from the jacket opens a hole at the shoulder bearing.");
            CollectionAssert.AreEqual(jacket.bindposes, fitted.bindposes);
            CollectionAssert.AreEqual(jacket.boneWeights, fitted.boneWeights);
            Assert.That(fitted.vertices.SequenceEqual(jacket.vertices), Is.False,
                "The sleeve must be fitted to the bearing.");
        }

        [Test]
        public void MoritaImport_KeepsSkinnedBodyHeadAndForearmOnTheirBones()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(Path);
            Assert.IsNotNull(importer, Path);
            Assert.That(importer.animationType, Is.EqualTo(ModelImporterAnimationType.Generic), "rig type");
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var skins = asset.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.That(skins.Select(s => s.name), Is.SupersetOf(new[] { "Morita_Body", "Morita_Head", "Morita_LeasedForearm" }));
            foreach (var skin in skins)
                Assert.That(skin.bones.Length, Is.GreaterThan(0), skin.name + " bones");
            var nodes = asset.GetComponentsInChildren<Transform>(true).Select(t => t.name).ToList();
            Assert.That(nodes, Is.SupersetOf(new[] { "Hips", "Neck", "LeftUpperArm", "RightUpperArm", "LeasedShell" }));
        }
    }
}
