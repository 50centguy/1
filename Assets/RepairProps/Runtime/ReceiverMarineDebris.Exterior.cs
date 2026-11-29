using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps
{
    public sealed partial class ReceiverMarineDebris
    {
        static readonly string[] BodySurfaces =
        {
            "RX_FrontShell", "RX_RearShell", "RX_SideRail_L", "RX_SideRail_R",
            "RX_CornerGuard_L", "RX_CornerGuard_R", "RX_BottomFoot", "RX_GrilleFrame",
            "RX_HousingInner", "RX_InnerCarrier", "RX_BatteryCassette",
        };
        static readonly int ClosedToReceiver = Shader.PropertyToID("_ClosedToReceiver");
        readonly HashSet<Transform> bodyDecoration = new HashSet<Transform>();
        Transform exterior, mountedCover, chassisKelp;

        public Transform Tide => exterior;
        public Transform ChassisKelp => chassisKelp;

        void BuildAssemblyTraces()
        {
            var flow = bridge.Flow;
            mountedCover = flow.GetObject("RX_RearCover");
            var cover = mountedCover != null ? mountedCover.GetComponent<MeshFilter>() : null;
            var shader = Resources.Load<Shader>("ReceiverFloodPatina");
            var texture = Resources.Load<Texture2D>("ReceiverOuterWaterline");
            if (cover == null || cover.sharedMesh == null || shader == null || texture == null) return;

            Matrix4x4 receiverSpace = transform.worldToLocalMatrix;
            Matrix4x4 coverSpace = receiverSpace * cover.transform.localToWorldMatrix;
            var unit = new Bounds(coverSpace.MultiplyPoint3x4(cover.sharedMesh.bounds.center), Vector3.zero);
            IncludeBounds(ref unit, cover.sharedMesh.bounds, coverSpace);
            foreach (string name in new[] { "RX_FrontShell", "RX_RearShell" })
            {
                var face = flow.GetObject(name)?.GetComponent<MeshFilter>();
                if (face != null && face.sharedMesh != null)
                    IncludeBounds(ref unit, face.sharedMesh.bounds, receiverSpace * face.transform.localToWorldMatrix);
            }

            floodedBounds = unit;
            bodyWipes = new WipeVolume(unit, "Receiver body water marks");
            coverWipes = new WipeVolume(unit, "Receiver cover water marks");
            assets.Add(bodyWipes.Texture);
            assets.Add(coverWipes.Texture);

            var patina = new Material(shader) { name = "Receiver saltwater patina" };
            assets.Add(patina);
            patina.SetTexture("_BaseMap", texture);
            patina.SetVector("_UnitMin", unit.min);
            patina.SetVector("_UnitSize", unit.size);

            // The cover's parking proxy uses the same mesh and local frame. Preserve this matrix as it moves.
            exterior = AddWaterline(cover, patina, coverSpace, coverWipes);
            foreach (string name in BodySurfaces)
            {
                var part = flow.GetObject(name)?.GetComponent<MeshFilter>();
                if (part == null || part.sharedMesh == null) continue;
                bodyDecoration.Add(AddWaterline(part, patina, receiverSpace * part.transform.localToWorldMatrix, bodyWipes));
            }

            var battery = flow.GetObject("RX_BatteryCassette")?.GetComponent<MeshCollider>();
            if (battery != null && battery.sharedMesh != null) BuildChassisKelp(battery);
        }

        static void IncludeBounds(ref Bounds unit, Bounds mesh, Matrix4x4 toReceiver)
        {
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? mesh.min.x : mesh.max.x,
                    (i & 2) == 0 ? mesh.min.y : mesh.max.y, (i & 4) == 0 ? mesh.min.z : mesh.max.z);
                unit.Encapsulate(toReceiver.MultiplyPoint3x4(corner));
            }
        }

        Transform AddWaterline(MeshFilter source, Material patina, Matrix4x4 closedPose, WipeVolume wipes)
        {
            waterParts.Add(source.transform, closedPose);
            var layer = Render("RX_Waterline_" + source.name, source.transform, source.sharedMesh, patina);
            layer.gameObject.layer = source.gameObject.layer;
            var renderer = layer.GetComponent<MeshRenderer>();
            var materials = new Material[source.sharedMesh.subMeshCount];
            for (int i = 0; i < materials.Length; i++) materials[i] = patina;
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            // The waterline samples the closed assembly, regardless of subsequent part or camera motion.
            var properties = new MaterialPropertyBlock();
            properties.SetMatrix(ClosedToReceiver, closedPose);
            properties.SetTexture(WipeMask, wipes.Texture);
            renderer.SetPropertyBlock(properties);
            return layer;
        }

        void BuildChassisKelp(MeshCollider battery)
        {
            var holder = battery.transform;
            var bounds = battery.sharedMesh.bounds;
            Physics.SyncTransforms();
            Vector3 OnBattery(Vector2 uv, float lift)
            {
                var point = new Vector3(Mathf.Lerp(bounds.min.x, bounds.max.x, uv.x),
                    Mathf.Lerp(bounds.min.y, bounds.max.y, uv.y), bounds.min.z - .04f);
                var ray = new Ray(holder.TransformPoint(point), holder.forward);
                point.z = battery.Raycast(ray, out var hit, 1f) ? holder.InverseTransformPoint(hit.point).z : bounds.min.z;
                point.z -= lift;
                return point;
            }

            var strip = Material("Kelp under the battery rim", new Color(.30f, .38f, .105f), .28f);
            var fold = Material("Faded kelp fold", new Color(.56f, .65f, .25f), .32f);
            strip.SetFloat("_Cull", (float)CullMode.Off);
            fold.SetFloat("_Cull", (float)CullMode.Off);
            var path = new[] { new Vector2(.94f,.64f), new Vector2(.88f,.66f), new Vector2(.80f,.64f),
                new Vector2(.74f,.60f), new Vector2(.69f,.62f) };
            chassisKelp = Ribbon("RX_ChassisKelp", holder, path, new[] { .008f, .028f, .032f, .019f, .003f },
                .0021f, strip, OnBattery);
            Ribbon("Fold", chassisKelp, path, new[] { .003f, .007f, .009f, .004f, .001f }, .0028f, fold, OnBattery);
            chassisKelp.gameObject.SetActive(false);
        }
    }
}
