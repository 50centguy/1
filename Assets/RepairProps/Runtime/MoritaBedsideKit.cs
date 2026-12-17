using System.Linq;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    // The consumable stays in the room, in the player's hand and then in Morita's hand.
    // Only the two explicit actions (taking and offering) have pick volumes.
    internal sealed class MoritaBedsideKit : MonoBehaviour
    {
        Transform inhaler, mouthTarget;
        Vector3 parked, offeredFrom, beltNear, beltFar;
        Quaternion shelfRotation, offeredRotation;
        Collider pickup;
        Material finish;
        LineRenderer belt;
        public Vector3 Grip => inhaler.TransformPoint(new Vector3(0, -.018f, 0));

        public void Build(SurgeryPatientRuntime patient, SurgeryTableV2Runtime table)
        {
            var head = patient.BoneTransform(SurgeryPatientRuntime.Bone.Head);
            var side = patient.SideDir;
            finish = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            finish.SetFloat("_Smoothness", .37f);
            var holder = new GameObject("Headrest inhaler holder").transform;
            holder.SetParent(transform, false);
            holder.position = head.position + side*.33f - table.HeadDir*.035f;
            holder.rotation = Quaternion.LookRotation(table.HeadDir, Vector3.up);
            Part(holder, "Headrest clamp", PrimitiveType.Cube, Vector3.down*.025f,
                new Vector3(.23f,.027f,.095f), new Color(.16f,.19f,.19f));
            parked = holder.position + side*.074f + Vector3.up*.066f;
            shelfRotation = Quaternion.LookRotation(-side, Vector3.up);
            inhaler = new GameObject("Analgesic inhaler").transform;
            inhaler.SetParent(transform, false);
            inhaler.SetPositionAndRotation(parked, shelfRotation);
            Part(inhaler, "Enamel housing", PrimitiveType.Capsule, Vector3.zero,
                new Vector3(.054f,.058f,.044f), new Color(.74f,.78f,.70f));
            Part(inhaler, "Dose collar", PrimitiveType.Cylinder, Vector3.up*.034f,
                new Vector3(.055f,.008f,.047f), new Color(.18f,.43f,.41f));
            Part(inhaler, "Metered cap", PrimitiveType.Cylinder, Vector3.up*.053f,
                new Vector3(.042f,.012f,.040f), new Color(.64f,.35f,.15f));
            Part(inhaler, "Angled mouthpiece", PrimitiveType.Cube, new Vector3(0,-.032f,.026f),
                new Vector3(.040f,.023f,.051f), new Color(.22f,.36f,.33f));
            var trigger = inhaler.gameObject.AddComponent<BoxCollider>();
            trigger.size = new Vector3(.074f,.15f,.095f);
            pickup = trigger;
            inhaler.gameObject.AddComponent<SurgeryTableControl>().Configure(SurgeryControlKind.Inhaler, "止痛吸入器");

            mouthTarget = new GameObject("Offer inhaler to Morita").transform;
            mouthTarget.SetParent(head, false);
            mouthTarget.localPosition = new Vector3(0,.035f,.135f);
            mouthTarget.gameObject.AddComponent<SphereCollider>().radius = .113f;
            mouthTarget.gameObject.AddComponent<SurgeryTableControl>().Configure(SurgeryControlKind.OfferInhaler, "递给森田");
            mouthTarget.gameObject.SetActive(false);

            var strap = table.Controls.First(c => c.Kind == SurgeryControlKind.Strap);
            // Sample both ends of the authored closed chest belt at its flat pose, including inactive meshes.
            var closed = strap.transform.Find(strap.name + "_Closed");
            var corners = closed.GetComponentsInChildren<MeshFilter>(true).SelectMany(f =>
                f.sharedMesh.vertices.Select(v => f.transform.TransformPoint(v))).ToArray();
            var across = corners.OrderBy(p => Vector3.Dot(p, side)).ToArray();
            int end = Mathf.Max(1, across.Length / 20);
            beltNear = across.Skip(across.Length-end).Aggregate(Vector3.zero,(a,b)=>a+b)/end;
            beltFar = across.Take(end).Aggregate(Vector3.zero,(a,b)=>a+b)/end;
            var strip = new GameObject("Loose chest webbing");
            strip.transform.SetParent(transform,false);
            belt = strip.AddComponent<LineRenderer>();
            belt.sharedMaterial = finish;
            Tint(belt, new Color(.29f,.24f,.16f));
            belt.widthMultiplier = .053f;
            belt.positionCount = 9;
            belt.gameObject.SetActive(false);
        }

        void Part(Transform parent, string label, PrimitiveType type, Vector3 position, Vector3 scale, Color color)
        {
            var obj = GameObject.CreatePrimitive(type);
            obj.name = label;
            var hit = obj.GetComponent<Collider>();
            hit.enabled = false;
            Destroy(hit);
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = scale;
            var renderer = obj.GetComponent<Renderer>();
            renderer.sharedMaterial = finish;
            Tint(renderer, color);
        }

        static void Tint(Renderer r, Color color)
        {
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            r.SetPropertyBlock(block);
        }

        public void Take()
        {
            pickup.enabled = false;
            mouthTarget.gameObject.SetActive(true);
        }

        public void Hold(Camera view)
        {
            if (view == null) return;
            inhaler.SetPositionAndRotation(view.transform.TransformPoint(new Vector3(.14f,-.115f,.38f)), view.transform.rotation);
        }

        public void Offer()
        {
            mouthTarget.gameObject.SetActive(false);
            offeredFrom = inhaler.position;
            offeredRotation = inhaler.rotation;
        }

        public void Inhale(Transform head, Vector3 mouth, float time)
        {
            float reach = Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.63f,time));
            float lower = Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.68f,2.38f,time));
            var contactRotation = Quaternion.LookRotation(-head.forward, head.up);
            var contact = mouth - contactRotation * new Vector3(0,-.032f,.052f);
            var position = Vector3.Lerp(Vector3.Lerp(offeredFrom, contact, reach), parked, lower);
            var rotation = Quaternion.Slerp(Quaternion.Slerp(offeredRotation,contactRotation,reach),shelfRotation,lower);
            inhaler.SetPositionAndRotation(position,rotation);
        }

        public void PullBelt(float fraction)
        {
            belt.gameObject.SetActive(fraction > .005f && fraction < .999f);
            if (!belt.gameObject.activeSelf) return;
            for (int i=0; i<belt.positionCount; i++)
            {
                float u = fraction*i/(belt.positionCount-1);
                belt.SetPosition(i, Vector3.Lerp(beltNear,beltFar,u) + Vector3.up*(.135f*Mathf.Sin(u*Mathf.PI)));
            }
        }

        public void Stow()
        {
            mouthTarget.gameObject.SetActive(false);
            inhaler.SetPositionAndRotation(parked, shelfRotation);
            pickup.enabled = false;
            belt.gameObject.SetActive(false);
        }

        void OnDestroy() { if (finish != null) Destroy(finish); }
    }
}
