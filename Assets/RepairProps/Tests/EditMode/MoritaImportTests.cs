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
