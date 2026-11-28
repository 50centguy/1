using UnityEngine;

namespace BorderRepair.RepairProps
{
    public sealed partial class B1CornerWorkshop
    {
        // Remove superseded meshes from this instance before registering pick targets or batching.
        public static void ArrangeServiceDesk(Transform bench, Transform host, Vector3 front)
        {
            var retired = Node(host, "Retired B1 desk dressing", Vector3.zero);
            retired.gameObject.SetActive(false);
            var retiredNames = new System.Collections.Generic.HashSet<string>
            {
                "BV2_WristStrap", "BV2_PegTools", "BV2_WallTools", "BV2_WallPrints", "BV2_WallOrders",
                "BV2_HelperArm", "BV2_HelperArm_Ring", "BV2_ScrewBowl", "BV2_PartsTray", "BV2_Crt_Keyboard",
                "BV2_SealKit", "BV2_SealTapeWrap", "BV2_CleaningSupplies", "BV2_CartReader", "BV2_TapeAndSpool",
                "BV2_WorkOrder", "BV2_Clipboard", "BV2_WallShelf", "BV2_ShelfGoods", "BV2_RentNote", "BV2_RentNoteTape",
                "BV2_Mug", "BV2_DrinkCan", "BV2_CrushedCan", "BV2_NoodleCup", "BV2_Succulent", "BV2_Walkman",
                "BV2_CableTrunk", "BV2_PowerStrip", "BV2_PowerStrip_Tape", "BV2_Scope", "BV2_Scope_Controls",
                "BV2_Riser", "BV2_Scope_Tube", "BV2_Solder_Iron", "BV2_Solder_Stand", "BV2_Solder_Station", "BV2_Solder_Cable",
                "BV2_Polaroid", "BV2_PolaroidTape", "BV2_Holo_Koi", "BV2_HoloPuck",
                "BV2_LuckyCat", "BV2_LuckyCat_Arm", "BV2_MiniUnit07", "BV2_MiniUnit07_Face",
                "BV2_DataShards", "BV2_DataShards_LitAmber", "BV2_DataShards_LitPink", "BV2_DataShards_LitGreen",
                "BV2_Cassette_0", "BV2_Cassette_1", "BV2_Cassette_0_Label", "BV2_Cassette_1_Label"
            };
            var right = Vector3.Cross(front, Vector3.up).normalized;
            var mat = System.Array.Find(bench.GetComponentsInChildren<MeshRenderer>(), r => r.name == "BV2_Mat");
            var surface = mat.bounds;
            var rack = new System.Collections.Generic.HashSet<Transform>();
            foreach (var t in bench.GetComponentsInChildren<Transform>())
            {
                if (retiredNames.Contains(t.name)) t.SetParent(retired, true);
                else if (t.name == "BV2_Organizer") t.position -= right * .32f + Vector3.up * .125f;
                else if (t.name == "BV2_ToolTray" || t.name == "BV2_ToolTray_Tag" ||
                         t.GetComponent<RepairBenchProp>()?.Kind == RepairBenchPropKind.Tool)
                    rack.Add(t);
            }
            // Move each complete tool (with its mesh, tip and pick volume) once, before it records its home.
            foreach (var t in rack)
            {
                var parent = t.parent;
                while (parent != null && !rack.Contains(parent)) parent = parent.parent;
                if (parent == null) t.position -= right * .32f;
            }

            // The hand tools lie side by side on a rail behind the parking bay, tips to the wall and handles toward the
            // player, so from the repair camera each is a separate click. The tall solvent bottle stands at the end.
            // B1_InteriorArt's tool rest points (B1BenchToolRestPoints) hold the same layout and win when loaded.
            var back = surface.center - front * .32f - right * .21f;
            back.y = surface.max.y + .012f;
            foreach (var tool in bench.GetComponentsInChildren<RepairBenchProp>(true))
            {
                float across, turn;
                switch (tool.name)
                {
                    case "BV2_Tool_Screwdriver": across = -.135f; turn = 0; break;
                    case "BV2_Tool_Spudger": across = -.085f; turn = 0; break;
                    case "BV2_Tool_Cleaner": across = -.035f; turn = 0; break;
                    case "BV2_Tool_Scraper": across = .012f; turn = -90; break;
                    case "BV2_Tool_Solvent": across = .06f; turn = 90; break;
                    default: continue;
                }
                var toolMesh = tool.GetComponent<MeshRenderer>();
                tool.transform.rotation = Quaternion.AngleAxis(turn,Vector3.up) * tool.transform.rotation;
                var bounds = toolMesh.bounds;
                float halfDeep = Mathf.Abs(front.x) * bounds.extents.x + Mathf.Abs(front.z) * bounds.extents.z;
                tool.transform.position += back + right * across + front * halfDeep - new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            }
            // Fold the articulated lamp lower, keeping the lamp switch, shade and light in the same rig.
            var lamp = System.Array.Find(bench.GetComponentsInChildren<MeshRenderer>(), r => r.name == "BV2_Lamp");
            var stand = Node(bench, "Task lamp mounting", Vector3.zero);
            stand.SetPositionAndRotation(lamp.bounds.center, Quaternion.identity);
            foreach (var part in bench.GetComponentsInChildren<Transform>())
                if (!part.IsChildOf(stand) && (part.name == "BV2_Lamp" || part.name.StartsWith("BV2_Lamp_", System.StringComparison.Ordinal)))
                    part.SetParent(stand, true);
            // The old FBX bulb is offset sideways from its shade. Seat the emitter inside the shade mouth.
            var lampMeshes = stand.GetComponentsInChildren<MeshRenderer>();
            var shade = System.Array.Find(lampMeshes, r => r.name == "BV2_Lamp_Head").bounds;
            var emitter = System.Array.Find(lampMeshes, r => r.name == "BV2_Lamp_Bulb");
            emitter.transform.position += shade.center - Vector3.up * (shade.extents.y - .015f) - emitter.bounds.center;
            stand.localScale = new Vector3(1f,.79f,1f);
            stand.rotation = Quaternion.AngleAxis(36f,Vector3.up) * stand.rotation;
            var frame = Node(bench, "Cutting mat footprint", Vector3.zero);
            frame.SetPositionAndRotation(mat.bounds.center, Quaternion.LookRotation(-front, Vector3.up));
            mat.transform.SetParent(frame, true);
            frame.localScale = new Vector3(1.48f, 1f, 1.09f);
        }

        // Positions on the desk are relative to the centre of the cutting mat.
        // X runs towards the loupe, Z towards the pegboard, Y starts at the mat surface.
        void DressServiceBench(Bounds mat)
        {
            var desk = Node(workshop, "B1 desk accessories", new Vector3(mat.center.x, mat.max.y, mat.center.z));
            desk.localRotation = Quaternion.Euler(0, -90, 0);
            Box(desk, "Power supply shelf", -.365f,.235f,.355f, .455f,.013f,.185f,graphite);
            foreach (float x in new[]{-.56f,-.17f})
                Box(desk, "Shelf bracket",x,.208f,.426f,.016f,.054f,.049f,steel);
            Place(desk,"D11",new Vector3(-.43f,.242f,.356f),new Vector3(.218f,.118f,.168f),new Vector3(0,180,0));
            Place(desk,"D20",new Vector3(-.235f,.242f,.34f),new Vector3(.196f,.025f,.126f),new Vector3(0,180,0));
            Place(desk,"D28",new Vector3(-.235f,.286f,.422f),new Vector3(.128f,.002f,.082f),new Vector3(-77f,0,0));
            Box(desk,"Tester and drawer plinth",-.32f,.016f,.40f,.72f,.034f,.144f,graphite);
            Box(desk,"Hand tool rail",-.245f,.006f,.212f,.25f,.012f,.234f,graphite);
            foreach (float x in new[]{-.10f,.028f})
                Box(desk,"Pegboard tool clip",x,.193f,.54f,.034f,.010f,.037f,steel);
            Place(desk,"D22",new Vector3(-.096f,.168f,.517f),new Vector3(.139f,.023f,.026f),new Vector3(0,0,-75));
            Place(desk,"D23",new Vector3(.028f,.160f,.518f),new Vector3(.146f,.014f,.016f),new Vector3(0,0,82));
            HangMaskingTape(desk);
            Box(desk,"Supply caddy",.48f,.006f,.19f,.094f,.012f,.144f,traySteel);
            foreach (float side in new[]{-1f,1f})
            {
                Box(desk,"Caddy side",.48f+side*.046f,.015f,.19f,.004f,.024f,.144f,traySteel);
                Box(desk,"Caddy end",.48f,.015f,.19f+side*.071f,.094f,.024f,.004f,traySteel);
            }
            Place(desk,"D25",new Vector3(.48f,.012f,.17f),new Vector3(.036f,.09f,.037f));
            var cradle=Place(desk,"D29",new Vector3(-.035f,0,.056f),new Vector3(.176f,.010f,.230f));
            if (cradle != null)
            {
                receiverCradle = cradle;
                // Two rubber chocks support the raised end of the inclined housing.
                foreach(float side in new[]{-.057f,.057f})
                    Box(desk,"Receiver cradle rubber stop",-.035f+side,.021f,.108f,.015f,.04f,.023f,rubber);
            }
        }

        void HangMaskingTape(Transform desk)
        {
            var roll = Node(desk, "Masking tape roll", new Vector3(.069f,.258f,.522f));
            var tape = new Material(graphite) { name="Paper masking tape", mainTexture=null, color=new Color(.58f,.47f,.31f) };
            owned.Add(tape);
            Box(roll,"Storage peg",0,.024f,.006f,.010f,.010f,.066f,steel);
            var shell = new Sheet();
            Vector3 Point(float angle, float radius, float z) =>
                new Vector3(Mathf.Cos(angle)*radius,Mathf.Sin(angle)*radius,z);
            for (int i=0;i<24;i++)
            {
                float a=i*Mathf.PI/12f, b=(i+1)*Mathf.PI/12f;
                var inner=Point(a,.029f,-.015f); var nextInner=Point(b,.029f,-.015f);
                var outer=Point(a,.044f,-.015f); var nextOuter=Point(b,.044f,-.015f);
                var thickness=Vector3.forward*.030f;
                shell.Quad(inner,nextInner,nextOuter,outer);
                shell.Quad(outer,nextOuter,nextOuter+thickness,outer+thickness);
                shell.Quad(inner+thickness,nextInner+thickness,nextInner,inner);
            }
            Mount(roll,"Tape winding",shell,tape);
        }

        void DressPaintBooth(Transform booth)
        {
            Place(booth,"P09",new Vector3(.106f,.0245f,0),new Vector3(.639f,.005f,.515f));
            Place(booth,"P04",new Vector3(-.327f,.0245f,-.074f),new Vector3(.231f,.211f,.323f),new Vector3(0,180f,0));
            var cards = Node(booth,"Sloping sample display",new Vector3(-.327f,.040f,-.222f));
            cards.localRotation = Quaternion.Euler(-32f,0,0);
            Place(cards,"P02",new Vector3(0,.004f,.086f),new Vector3(.145f,.010f,.197f),new Vector3(0,90f,0));
            Place(cards,"P03",new Vector3(0,.004f,.259f),new Vector3(.195f,.003f,.108f),new Vector3(0,-4f,0));
            // The sample display is a heavy sloped tray, so its front edge needs a
            // visible shelf and two feet instead of reading as a floating panel.
            Box(booth,"Sample display lower shelf",-.327f,.031f,-.222f,.250f,.012f,.198f,traySteel);
            Box(booth,"Sample display left foot",-.435f,.050f,-.222f,.018f,.050f,.046f,graphite);
            Box(booth,"Sample display right foot",-.219f,.050f,-.222f,.018f,.050f,.046f,graphite);
            Box(booth,"Sample display rear brace",-.327f,.055f,-.135f,.022f,.058f,.018f,graphite);
            Place(booth,"P05",new Vector3(.405f,.238f,-.095f),new Vector3(.096f,.075f,.073f),new Vector3(0,90f,0));
            var clamp = Place(booth,"P01",new Vector3(0,.085f,-.038f),new Vector3(.175f,.106f,.113f));
            if (clamp != null) SpraySeatHeight = .075f;
        }

        // One shallow carrier locates the loose cover and the existing removable bath insert.
        // Rails follow the clear positions found by the real part-packing pass.
        internal void MakeReceiverPartsCarrier(Transform parking,Bounds cover,Bounds insert,float surface)
        {
            var outline=cover;
            outline.Encapsulate(insert);
            outline.Expand(new Vector3(.012f,0,.012f));
            var root=Node(parking,"Receiver service parts carrier",Vector3.zero);
            root.position=new Vector3(outline.center.x,surface,outline.center.z);
            float width=outline.size.x, depth=outline.size.z;
            Box(root,"Pressed tray floor",0,-.0008f,0,width,.002f,depth,traySteel);
            foreach(float side in new[]{-1f,1f})
            {
                Box(root,"Folded tray side",side*width*.5f,.003f,0,.002f,.006f,depth,graphite);
                Box(root,"Folded tray end",0,.003f,side*depth*.5f,width,.006f,.002f,graphite);
            }
            // Use only a free portion of the packed tray for the antistatic parts bag.
            float start=cover.max.x+.004f, end=outline.max.x-.004f;
            if (end-start >= .052f && cover.max.z+.003f < insert.min.z)
            {
                var pocket=Node(root,"Small parts pocket",Vector3.zero);
                pocket.SetPositionAndRotation(new Vector3((start+end)*.5f,surface+.001f,cover.center.z),
                    Quaternion.Euler(0,-90,0));
                Place(pocket,"D26",Vector3.zero,new Vector3(.082f,.004f,.049f));
                Box(pocket,"Pocket divider",0,.003f,-.028f,.085f,.006f,.002f,steel);
            }
            var bay=Node(root,"Cover bay",Vector3.zero);
            bay.position=new Vector3(cover.center.x,surface,cover.center.z);
            Box(bay,"Stamped cover pocket",0,.0006f,0,cover.size.x+.006f,.0012f,cover.size.z+.006f,steel);
            Box(bay,"Cover bay lip",0,.002f,cover.size.z*.5f+.002f,cover.size.x+.005f,.004f,.002f,graphite);
        }

        Transform receiverCradle;
        public Vector3? ReceiverBenchSeat => receiverCradle != null ? receiverCradle.position + Vector3.up*.006f : null;
        public float SpraySeatHeight { get; private set; }

        readonly System.Collections.Generic.Dictionary<string,Material> stationFinishes =
            new System.Collections.Generic.Dictionary<string,Material>();

        // Fit the imported asset about its bottom centre before applying its shelf or rack angle.
        Transform Place(Transform parent,string id,Vector3 foot,Vector3 size,Vector3 angles=default,bool keepPartNames=false)
        {
            var prefab=Resources.Load<GameObject>("WorkbenchStations40/"+id);
            var texture=Resources.Load<Texture2D>("WorkbenchStations40/"+id+"-color");
            if (prefab==null || texture==null) return null;
            var pivot=Node(parent,"W40 "+id,foot);
            var instance=Instantiate(prefab,pivot,false).transform;
            var renderers=instance.GetComponentsInChildren<MeshRenderer>();
            var rotation=pivot.rotation;
            pivot.rotation=Quaternion.identity;
            var bounds=renderers[0].bounds;
            foreach(var r in renderers) bounds.Encapsulate(r.bounds);
            var basePoint=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            instance.position+=pivot.position-basePoint;
            pivot.localScale=new Vector3(size.x/bounds.size.x,size.y/bounds.size.y,size.z/bounds.size.z);
            pivot.rotation=rotation;
            pivot.localRotation*=Quaternion.Euler(angles);
            if (!stationFinishes.TryGetValue(id,out var material))
            {
                material=new Material(graphite) { name="B1 "+id, mainTexture=texture, mainTextureScale=Vector2.one,
                    mainTextureOffset=Vector2.zero, color=Color.white };
                material.SetFloat("_Metallic",.06f);
                material.SetFloat("_Smoothness",.21f);
                if (id == "P03")
                {
                    // Stencil stock is matte; the adjacent lacquered spray samples keep their gloss.
                    material.color = new Color(.88f,.87f,.84f);
                    material.SetFloat("_Metallic",0f);
                    material.SetFloat("_Smoothness",.06f);
                    material.SetFloat("_Glossiness",.06f);
                    material.SetFloat("_SpecularHighlights",0f);
                    material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                }
                stationFinishes.Add(id,material);
                owned.Add(material);
            }
            foreach(var r in renderers)
            {
                if (!keepPartNames) r.name="W40 "+id+" mesh";
                r.sharedMaterial=material;
            }
            return pivot;
        }
    }
}
