using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.EditorTools
{
    // Local set dressing. Operates on the current disk versions of both production scenes.
    public static class ClerkCabinRefit
    {
        const string Assets = "Assets/RepairProps/Art/NightClerkBedroom/Refit/";
        const string RootName = "Clerk cabin - twin shelves and handheld";

        static Scene Open(string path)
        {
            var scene = SceneManager.GetSceneByPath(path);
            if (!scene.isLoaded) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            if (scene.isDirty) throw new InvalidOperationException("Save pending changes to " + path + " before applying the cabin.");
            return scene;
        }

        static Transform Unique(Scene scene, string name) => scene.GetRootGameObjects()
            .SelectMany(o => o.GetComponentsInChildren<Transform>(true)).Single(t => t.name == name);

        static Transform Node(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Undo.RegisterCreatedObjectUndo(go, "Add cabin detail");
            return go.transform;
        }

        static void Coat(Renderer renderer, Material material)
        {
            if (!renderer) throw new InvalidOperationException("Cabin surface has no renderer");
            Undo.RecordObject(renderer, "Refinish cabin surface");
            var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
            int slots = mesh ? mesh.subMeshCount : Mathf.Max(1, renderer.sharedMaterials.Length);
            renderer.sharedMaterials = Enumerable.Repeat(material, slots).ToArray();
            if (PrefabUtility.IsPartOfPrefabInstance(renderer))
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }

        static void Hide(Renderer renderer)
        {
            Undo.RecordObject(renderer, "Retire old cabin drawing");
            renderer.enabled = false;
            if (PrefabUtility.IsPartOfPrefabInstance(renderer))
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }

        static T Require<T>(string path) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(Assets + path) ?? throw new InvalidOperationException("Missing cabin asset " + path);

        static Material Finish(string key, string texture, Color tint, float metallic, float gloss, bool normal = false)
        {
            var albedo = Require<Texture2D>(texture + ".png");
            var material = AssetDatabase.LoadAssetAtPath<Material>(Assets + key + ".mat");
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, Assets + key + ".mat");
            }
            material.SetTexture("_BaseMap", albedo);
            material.SetColor("_BaseColor", tint);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", gloss);
            if (normal)
            {
                string path = texture + "-normal.png";
                var importer = (TextureImporter)AssetImporter.GetAtPath(Assets + path);
                if (importer.textureType != TextureImporterType.NormalMap)
                {
                    importer.textureType = TextureImporterType.NormalMap;
                    importer.SaveAndReimport();
                }
                material.SetTexture("_BumpMap", Require<Texture2D>(path));
                material.SetFloat("_BumpScale", .44f);
                material.EnableKeyword("_NORMALMAP");
            }
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        static Bounds Size(Renderer[] renderers)
        {
            var b = renderers.First().bounds;
            foreach (var r in renderers.Skip(1)) b.Encapsulate(r.bounds);
            return b;
        }

        static Transform Marker(Transform model, string name) =>
            model.GetComponentsInChildren<Transform>(true).Single(t => t.name == name);

        // The Blender mesh is already fitted in metres. Resolve FBX axis and unit conversion
        // from its markers, then center the measured render bounds on the requested bottom contact.
        static Transform Model(Transform parent, string key, Vector3 foot, float yaw, float height)
        {
            var socket = Node(parent, key);
            socket.SetPositionAndRotation(foot, Quaternion.identity);
            var prefab = Require<GameObject>(key + ".fbx");
            var model = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, socket)).transform;
            var front = Marker(model,"DisplayFront");
            var up = Marker(model,"DisplayUp");
            var source = Quaternion.LookRotation(front.position - front.parent.position, up.position - up.parent.position);
            model.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up) * Quaternion.Inverse(source) * model.rotation;
            var renders = model.GetComponentsInChildren<MeshRenderer>();
            var mat = Finish(key, key, Color.white, key == "07-locker" ? .36f : .12f, .33f);
            foreach (var r in renders) Coat(r,mat);
            model.localScale *= height / Size(renders).size.y;
            var bounds = Size(renders);
            model.position += foot - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            PrefabUtility.RecordPrefabInstancePropertyModifications(model);
            socket.rotation = Quaternion.Euler(0,yaw,0);
            return socket;
        }

        static void Panel(Transform parent, string name, Vector3 center, Vector3 size, Material finish)
        {
            var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(panel.GetComponent<Collider>());
            panel.name = name;
            panel.transform.SetParent(parent,false);
            panel.transform.position = center;
            panel.transform.localScale = size;
            panel.GetComponent<Renderer>().sharedMaterial = finish;
        }

        static void InstallGame(Transform group, float topY)
        {
            var socket = Node(group, "Night Ferry charging station");
            socket.SetPositionAndRotation(new Vector3(2.928f,topY,4.594f), Quaternion.Euler(0,70,0));
            var baseModel = Model(socket,"10-dock",socket.position,70,.037f);
            var upper = Model(socket,"09-upper",socket.TransformPoint(new Vector3(0,.0083f,-.0105f)),70,.125f);
            upper.localRotation *= Quaternion.Euler(9,0,0);
            var ll=Marker(upper,"LCD_LL").position;
            var lr=Marker(upper,"LCD_LR").position;
            var ul=Marker(upper,"LCD_UL").position;
            var right=lr-ll;
            var upward=ul-ll;
            var quad=GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.name="Amber LCD";
            quad.transform.SetParent(upper,false);
            quad.transform.SetPositionAndRotation(ll+(right+upward)*.5f,Quaternion.LookRotation(Vector3.Cross(right,upward),upward));
            quad.transform.localScale=new Vector3(right.magnitude,upward.magnitude,1);
            var display=quad.GetComponent<MeshRenderer>();
            var glass=AssetDatabase.LoadAssetAtPath<Material>(Assets+"AmberLCD.mat");
            if (!glass)
            {
                glass=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(glass,Assets+"AmberLCD.mat");
            }
            display.sharedMaterial=glass;
            display.shadowCastingMode=ShadowCastingMode.Off;
            var pick=socket.gameObject.AddComponent<BoxCollider>();
            pick.center=new Vector3(0,.07f,0);
            pick.size=new Vector3(.086f,.13f,.048f);
            socket.gameObject.AddComponent<NightFerryHandheld>().Bind(upper,baseModel,display);
        }

        [MenuItem("Border Repair/Berth 04/Apply twin shelves and Night Ferry")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Apply the cabin in Edit Mode.");
            var art=Open(Berth04Playable.InteriorArtScene);
            var district=Open(Berth04Playable.DistrictScene);
            var room=Unique(art,"Night clerk - off shift");
            var rack=Unique(art,"Shelving - stock and parts");
            var west=Unique(art,"PF_Shelf (kit)");
            var plank=Unique(art,"Plank on blocks under the floor stock");
            var table=room.Find("Bedside top").GetComponent<Renderer>();
            var shell=Unique(district,"Back room - store and night shift (generated)");
            var walls=new[]{"Back room - west wall","Back room - east wall","Back room - back wall"}
                .Select(n=>shell.Find(n).GetComponent<Renderer>()).ToArray();
            var floor=shell.Find("Back room - floor").GetComponent<Renderer>();
            var crate=Unique(district,"Crate, bedside").GetComponent<Renderer>();
            if (Vector3.Distance(crate.bounds.center,new Vector3(3.12f,.22f,4.50f))>.035f ||
                Vector3.Distance(table.bounds.size,new Vector3(.52f,.028f,.46f))>.01f)
                throw new InvalidOperationException("Bedside geometry changed. Re-measure before fitting.");
            foreach (var key in new[]{"07-locker","08-bedside","09-upper","10-dock"})
            {
                var f=Require<GameObject>(key+".fbx");
                Marker(f.transform,"DisplayFront"); Marker(f.transform,"DisplayUp"); Require<Texture2D>(key+".png");
                if (f.GetComponentsInChildren<Collider>(true).Length!=0) throw new InvalidOperationException("Unexpected FBX colliders: "+key);
            }
            var steel=Finish("Blackened angle steel","Steel",Color.white,.64f,.35f,true);
            var enamel=Finish("Petrol blue enamel","Steel",new Color(.47f,.72f,.73f),.43f,.42f,true);
            var wood=Finish("Birch plywood","Birch",new Color(.80f,.76f,.67f),.04f,.28f,true);
            var wall=Finish("Olive dado and plaster","Dado",Color.white,0,.20f,true);
            var concrete=Finish("Sealed concrete","Concrete",new Color(.82f,.82f,.81f),.02f,.38f,true);
            var wool=Finish("Patched striped blanket","Wool",Color.white,0,.13f);
            var canvas=Finish("Unbleached canvas","Canvas",Color.white,0,.19f);
            var runner=Finish("Bound bedside runner","Runner",Color.white,0,.16f);
            Undo.IncrementCurrentGroup();
            int undo=Undo.GetCurrentGroup();
            try
            {
                var old=room.Find(RootName);
                if(old)Undo.DestroyObjectImmediate(old.gameObject);
                var group=Node(room,RootName);
                var westRenderer=west.GetComponentsInChildren<MeshRenderer>(true).Single();
                Coat(westRenderer,steel);
                foreach (Transform part in plank)
                {
                    if(part.name=="Plank")Coat(part.GetComponent<Renderer>(),wood);
                    if(part.name=="Block")Coat(part.GetComponent<Renderer>(),concrete);
                }
                foreach (Transform part in rack)
                {
                    if(part.name=="Upright") Coat(part.GetComponent<Renderer>(),enamel);
                    if(part.name!="Shelf")continue;
                    Undo.RecordObject(part,"Fit open shelves beside the locker");
                    part.position=new Vector3(.09f,part.position.y,part.position.z);
                    part.localScale=new Vector3(1.67f,part.localScale.y,part.localScale.z);
                    Coat(part.GetComponent<Renderer>(),wood);
                }
                Model(group,"07-locker",new Vector3(-.935f,0,5.50f),0,1.90f);
                Panel(group,"Cabinet rear panel",new Vector3(.09f,.988f,5.717f),new Vector3(1.67f,1.80f,.016f),enamel);
                Panel(group,"Cabinet end panel",new Vector3(.912f,.988f,5.50f),new Vector3(.015f,1.80f,.449f),enamel);
                foreach(var wallFace in walls)Coat(wallFace,wall);
                Coat(floor,concrete);
                foreach(var r in room.GetComponentsInChildren<MeshRenderer>(true))
                {
                    switch(r.name)
                    {
                        case "Striped wool throw": Coat(r,wool);break;
                        case "Linen pillow": case "Clean folded linen": case "Quilted canvas pad": case "Hand towel on basin lip": Coat(r,canvas);break;
                        case "Woven bedside mat": Coat(r,runner);break;
                        case "Bedside drawer": case "Drawer pull": Hide(r);break;
                    }
                }
                Hide(crate);
                // The listening corner reads the original renderer's bounds. Keep the active table as its sole anchor.
                Undo.RecordObject(table,"Keep the bedside interaction anchor");
                table.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
                Model(group,"08-bedside",new Vector3(3.12f,0,4.50f),90,.468f);
                InstallGame(group,table.bounds.max.y);
                if(group.GetComponentsInChildren<Collider>().Length!=1)
                    throw new InvalidOperationException("Only the tabletop handheld may receive a new collider.");
                EditorSceneManager.MarkSceneDirty(art); EditorSceneManager.MarkSceneDirty(district);
                Undo.CollapseUndoOperations(undo);
            }
            catch { Undo.RevertAllDownToGroup(undo); throw; }
            if(!EditorSceneManager.SaveScene(art) || !EditorSceneManager.SaveScene(district))
                throw new InvalidOperationException("Cabin scene save failed.");
            Debug.Log("ClerkCabinRefit applied: both original racks, four Tripo models, one tabletop pickup. District: four materials and one renderer.");
        }
    }
}
