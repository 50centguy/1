using System;
using System.Collections.Generic;
using UnityEngine;

namespace BorderRepair.Cleaning
{
    /// <summary>
    /// Per-instance dirt. Authored assets stay untouched; the visual and dedicated probe share a readable UV1 copy.
    /// Two ways to show it. Replacement (the customer items): swaps the renderer's mesh and materials for the dirt shader.
    /// Overlay (the repair props, whose shells appearance editing owns): the renderer is left exactly as authored and the
    /// dirt is drawn over it each frame, so it adds no component, mesh or material slot to the item.
    /// An overlay stays dormant until a cleaning controller is present: a scene with no way to wipe it shows no dirt.
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(1100)]   // draws after the bench presentation has posed its parts
    public sealed class CleanableSurface : MonoBehaviour
    {
        [SerializeField] Renderer target;
        [SerializeField] Mesh probeMesh;
        [SerializeField] Material dirtTemplate;
        [SerializeField] int resolution = 128;
        [SerializeField] byte[] uvCoverage;
        [SerializeField] int[] materialSlots;
        [SerializeField] int[] triangleSlots;
        [SerializeField] Color dirtColor = new Color(.32f, .215f, .105f, 1);
        [SerializeField, Range(0, 1)] float dirtAmount = .95f;
        [SerializeField, Range(0, 1)] float dirtSmoothness = .07f;
        [SerializeField, Range(.5f, 1)] float completionThreshold = .97f;
        [SerializeField] bool overlay;
        [SerializeField] byte[] bakedDirt;
        [SerializeField] int overlayBakeVersion;
        static bool overlayHost;
        /// <summary>Stains on top of the plain dirt (blood, oil). Off unless the scene's cleaning tool asks for
        /// them, so every other user of the component keeps plain dirt.</summary>
        public static bool StainsEnabled;
        /// <summary>The surface's dirt model (stain counts, progress), once initialised.</summary>
        public DirtMaskData Dirt => data;

        static int StableSeed(string text)
        {
            unchecked { uint h = 2166136261; foreach (char c in text ?? "") h = (h ^ c) * 16777619; return (int)(h & 0x7fffffff); }
        }
        Material overlayMaterial;
        Renderer standIn;
        bool probeRequested;
        bool resting = true;
        readonly Dictionary<Material, Material> replacements = new Dictionary<Material, Material>();
        readonly HashSet<int> selectedSlots = new HashSet<int>();
        DirtMaskData data;
        Texture2D mask;
        MaterialPropertyBlock block;
        GameObject probeObject;
        MeshCollider probe;
        MeshFilter visualMesh;
        Mesh originalMesh;
        bool dirty, completed;
        int tier;
        static readonly int MaskId = Shader.PropertyToID("_CleaningMask");
        public float Progress => data?.Progress ?? 0;
        /// <summary>Stains (blood, oil, glue) may leave this much of themselves behind and still count as cleaned.</summary>
        public const float StainSlack = .12f;
        // Clean = most of the dirt gone AND the stains dealt with: dusting around a blood stain does not finish the part.
        public bool IsClean => data != null && (data.HasAuthoredPatches
            ? data.AllAuthoredPatchesCleared : Progress >= completionThreshold && data.StainLeft <= StainSlack);
        public float StainLeft => data != null ? data.StainLeft : 0;
        /// <summary>What lies at this cleaning UV, or null where it is clean.</summary>
        public DirtKind? KindAt(Vector2 uv) => data?.KindAt(uv);
        public Renderer Target => target;
        public Mesh CleaningMesh => probeMesh;
        public Texture2D MaskTexture => mask;
        public bool Ready => data != null && target != null && probe != null;
        public event Action<float> ProgressChanged;
        public event Action Cleaned;
        /// <summary>进度向上跨过一个 10% 档（参数 1..10）。音效和反馈挂在这里，不挂每次笔刷更新。</summary>
        public event Action<int> ProgressTier;

        public float RemainingAt(Vector2 uv) => data != null ? data.RemainingAt(uv) : 0;

        // Labels can use the original authored exterior even where the cleaning lesson starts dirt-free.
        public bool HasBakedDirtAt(Vector2 uv)
        {
            if (bakedDirt == null || bakedDirt.Length != resolution * resolution) return false;
            int x = Mathf.Clamp((int)(uv.x * resolution), 0, resolution - 1);
            int y = Mathf.Clamp((int)(uv.y * resolution), 0, resolution - 1);
            return bakedDirt[y * resolution + x] >= 8;
        }
        /// <summary>prefab 里序列化的是旧值；手感数值由清洁控制器统一设定。</summary>
        public void SetCompletionThreshold(float value) => completionThreshold = Mathf.Clamp(value, .5f, 1);

        public void SetDirtAppearance(Color color, float opacity, float smoothness)
        {
            dirtColor = color; dirtAmount = Mathf.Clamp01(opacity); dirtSmoothness = Mathf.Clamp01(smoothness);
            foreach (var material in replacements.Keys)
            {
                material.SetColor("_DirtColor", dirtColor); material.SetFloat("_DirtAmount", dirtAmount);
                material.SetFloat("_DirtSmoothness", dirtSmoothness);
            }
        }

        public bool SameIsland(Vector2 a, Vector2 b) => data != null && data.SameIsland(a, b);

        public bool SetAuthoredPatches(byte[] density, byte[] kinds, Color32[] palette, Color dust)
        {
            if (!Ready || !overlay || data.HasAuthoredPatches) return false;
            var authored = DirtMaskData.FromAuthoredPatches(resolution, uvCoverage, density, kinds, palette);
            if (authored.AuthoredPatchLeft(DirtKind.Dust) == 0 || authored.AuthoredPatchLeft(DirtKind.Oil) == 0 ||
                authored.AuthoredPatchLeft(DirtKind.Glue) == 0) return false;
            data = authored;
            completed = false;
            tier = 0;
            overlayMaterial.SetColor("_DirtColor", dust);
            overlayMaterial.SetVector("_StainColorCutoff", new Vector4(.004f, .024f, 0, 0));
            Upload();
            return true;
        }

        public void Configure(Renderer renderer, Mesh readableProbe, Material template, int size, byte[] coverage, int[] slots, int[] triangleMaterialSlots)
        {
            Release();
            target = renderer; probeMesh = readableProbe; dirtTemplate = template; resolution = size;
            uvCoverage = coverage; materialSlots = slots; triangleSlots = triangleMaterialSlots;
            overlay = false; bakedDirt = null; overlayBakeVersion = 0;
            if (Application.isPlaying && isActiveAndEnabled) Initialize();
        }

        /// <summary>Overlay form: <paramref name="template"/> is an overlay material, <paramref name="dirt"/> the baked starting dirt per texel.</summary>
        public void ConfigureOverlay(Renderer renderer, Mesh readableProbe, Material template, int size, byte[] coverage, int[] slots, int[] triangleMaterialSlots, byte[] dirt, int bakeVersion)
        {
            Configure(renderer, readableProbe, template, size, coverage, slots, triangleMaterialSlots);
            Release();
            overlay = true; bakedDirt = dirt; overlayBakeVersion = bakeVersion;
            if (Application.isPlaying && isActiveAndEnabled) Initialize();
        }

        /// <summary>The installer's "nothing to do" test: complete overlay data from this bake version.</summary>
        public bool OverlayInstalled(int bakeVersion) => overlay && overlayBakeVersion == bakeVersion && target != null && probeMesh != null && dirtTemplate != null &&
            uvCoverage != null && uvCoverage.Length == resolution * resolution && bakedDirt != null && bakedDirt.Length == uvCoverage.Length;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOverlayHost() { overlayHost = false; StainsEnabled = false; }

        /// <summary>A cleaning controller came or went. Surfaces that were enabled before it arrived wake up here.</summary>
        public static void SetOverlayHost(bool present)
        {
            overlayHost = present;
            if (!present) return;
            foreach (var surface in FindObjectsByType<CleanableSurface>(FindObjectsSortMode.None))
                if (surface.overlay) surface.Initialize();
        }

        /// <summary>While the bench shows a parked copy of this part, the dirt follows the copy. Null returns it to the part.</summary>
        public void SetVisualStandIn(Renderer renderer, bool settled = true)
        {
            if (standIn == renderer && resting == settled) return;
            standIn = renderer;
            resting = settled;
            if (probe == null) return;
            // The cleaning atlas belongs to the original part, even when its visible mesh is on the table.
            probe.transform.SetParent(Shown.transform, false);
            probe.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            probe.transform.localScale = Vector3.one;
            SetProbeEnabled(probeRequested);
        }

        void OnEnable() { if (Application.isPlaying) Initialize(); }
        void OnDisable() { SetProbeEnabled(false); }
        void OnDestroy() => Release();

        void Initialize()
        {
            if (data != null) return;
            if (target == null || probeMesh == null || dirtTemplate == null || !probeMesh.isReadable ||
                uvCoverage == null || uvCoverage.Length != resolution * resolution || materialSlots == null) return;
            if (overlay && !overlayHost) return;
            data = overlay ? new DirtMaskData(resolution, uvCoverage, bakedDirt) : new DirtMaskData(resolution, uvCoverage);
            if (StainsEnabled) data.AddStains(StableSeed(transform.root.name + "/" + name));
            mask = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false, true)
                { name = name + "_CleaningMask_Runtime", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            if (overlay)
            {
                block = new MaterialPropertyBlock();
                overlayMaterial = new Material(dirtTemplate) { name = name + "_DirtOverlay_Runtime", hideFlags = HideFlags.DontSave };
                overlayMaterial.SetColor("_DirtColor", dirtColor); overlayMaterial.SetFloat("_DirtAmount", dirtAmount); overlayMaterial.SetFloat("_DirtSmoothness", dirtSmoothness);
                selectedSlots.UnionWith(materialSlots);
                CreateProbe();
                Upload();
                return;
            }
            visualMesh = target.GetComponent<MeshFilter>();
            if (visualMesh == null) { data = null; DestroyOwned(mask); mask = null; return; }
            originalMesh = visualMesh.sharedMesh;
            visualMesh.sharedMesh = probeMesh; // Same geometry/base UV0; a private, non-overlapping UV1 atlas controls cleaning.
            block = new MaterialPropertyBlock();
            var materials = target.sharedMaterials;
            foreach (int slot in materialSlots)
            {
                if (slot < 0 || slot >= materials.Length || materials[slot] == null) continue;
                selectedSlots.Add(slot);
                var original = materials[slot];
                var styled = new Material(dirtTemplate) { name = original.name + "_Cleanable_Runtime", hideFlags = HideFlags.DontSave };
                styled.CopyPropertiesFromMaterial(original);
                styled.shader = dirtTemplate.shader;
                styled.shaderKeywords = Array.Empty<string>();
                styled.renderQueue = 2000;
                styled.SetFloat("_Roughness", original.HasProperty("_Roughness") ? original.GetFloat("_Roughness") :
                    1 - (original.HasProperty("_Smoothness") ? original.GetFloat("_Smoothness") : .25f));
                styled.SetFloat("_UseNormal", original.HasProperty("_BumpMap") && original.GetTexture("_BumpMap") != null ? 1 : 0);
                styled.SetFloat("_UseMetallicMap", original.HasProperty("_MetallicGlossMap") && original.GetTexture("_MetallicGlossMap") != null ? 1 : 0);
                styled.SetColor("_DirtColor", dirtColor); styled.SetFloat("_DirtAmount", dirtAmount); styled.SetFloat("_DirtSmoothness", dirtSmoothness);
                replacements.Add(styled, original); materials[slot] = styled;
            }
            target.sharedMaterials = materials;
            CreateProbe();
            Upload();
        }

        // Runtime probes are parented under the part, so their names land in every walk of the item's hierarchy.
        // A fixed name made them ambiguous for name-keyed lookups (RepairPropFlow rejects duplicate object names),
        // so each probe gets its own suffix instead.
        static int runtimeProbeSerial;

        void CreateProbe()
        {
            probeObject = new GameObject("CleaningProbe_Runtime_" + ++runtimeProbeSerial) { layer = 2, hideFlags = HideFlags.DontSave };
            probeObject.transform.SetParent(target.transform, false);
            probe = probeObject.AddComponent<MeshCollider>(); probe.sharedMesh = probeMesh; probe.convex = false;
            probe.enabled = false;
        }

        public void SetProbeEnabled(bool value)
        {
            probeRequested = value;
            if (probe != null) probe.enabled = value && resting && enabled && Shown != null && Shown.enabled
                && Shown.gameObject.activeInHierarchy;
        }

        public bool Raycast(Ray ray, float distance, out RaycastHit hit)
        {
            hit = default;
            return Ready && probe.enabled && Shown != null && Shown.enabled && Shown.gameObject.activeInHierarchy && probe.Raycast(ray, out hit, distance);
        }

        public bool AcceptsHit(RaycastHit hit) => hit.collider == probe && hit.triangleIndex >= 0 &&
            triangleSlots != null && hit.triangleIndex < triangleSlots.Length && selectedSlots.Contains(triangleSlots[hit.triangleIndex]);

        public bool Wipe(Vector2 uv, float radius, float strength, CleanMethod method = CleanMethod.Any)
        {
            if (data == null || !data.Paint(uv, radius, strength, true, method)) return false;
            if (IsClean) data.Clear();
            dirty = true;
            Notify();
            return true;
        }

        /// <summary>The renderer the dirt is drawn on right now: the bench's parked copy while there is one.</summary>
        public Renderer Shown => standIn != null ? standIn : target;

        /// <summary>Glue left by a label pulled off this surface: new dirt at <paramref name="uv"/> (cleaning UV).</summary>
        public bool AddResidue(Vector2 uv, float radius, Color32 colour)
        {
            if (data == null || !data.AddResidue(uv, radius, colour)) return false;
            dirty = true; tier = Mathf.Min(tier, Mathf.FloorToInt(Progress * 10));
            if (!IsClean) completed = false;
            ProgressChanged?.Invoke(Progress);
            return true;
        }

        public void ResetDirt() { if (data == null) return; data.Reset(); completed = false; dirty = true; tier = 0; Notify(); }
        public void CleanAll() { if (data == null) return; data.Clear(); dirty = true; Notify(); }
        public string ExportMask() => data?.Export();
        public bool ImportMask(string encoded)
        {
            if (data == null || !data.Import(encoded)) return false;
            dirty = true; completed = false; tier = Mathf.FloorToInt(Progress * 10); Notify();
            return true;
        }

        void Notify()
        {
            ProgressChanged?.Invoke(Progress);
            int now = Mathf.FloorToInt(Progress * 10);
            if (now > tier) { tier = now; ProgressTier?.Invoke(now); }
            if (IsClean && !completed) { completed = true; Cleaned?.Invoke(); }
        }

        void LateUpdate()
        {
            if (dirty) Upload();
            if (overlayMaterial != null) DrawOverlay();
        }

        // The repair flow keeps an inventory-only part inactive while the bench shows its proxy.
        // In that case Unity does not dispatch LateUpdate to the surface which owns the mask.
        public void DrawParkedOverlay()
        {
            if (enabled && !gameObject.activeInHierarchy && standIn != null) LateUpdate();
        }

        void DrawOverlay()
        {
            if (Progress >= 1) return;   // nothing left to show: a clean part costs no draw
            var shown = standIn != null ? standIn : target;
            if (shown == null || !shown.enabled || !shown.gameObject.activeInHierarchy) return;
            var pose = shown.transform.localToWorldMatrix;
            foreach (int slot in materialSlots)
                Graphics.DrawMesh(probeMesh, pose, overlayMaterial, shown.gameObject.layer, null, slot, block, UnityEngine.Rendering.ShadowCastingMode.Off, true);
        }

        public void Upload()
        {
            if (mask == null || target == null) return;
            mask.SetPixels32(data.Pixels); mask.Apply(false, false);
            if (overlay) block.SetTexture(MaskId, mask);
            else { target.GetPropertyBlock(block); block.SetTexture(MaskId, mask); target.SetPropertyBlock(block); }
            dirty = false;
        }

        void Release()
        {
            if (visualMesh != null && visualMesh.sharedMesh == probeMesh) visualMesh.sharedMesh = originalMesh;
            visualMesh = null; originalMesh = null;
            if (target != null && replacements.Count > 0)
            {
                var materials = target.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] != null && replacements.TryGetValue(materials[i], out var original)) materials[i] = original;
                target.sharedMaterials = materials;
                target.GetPropertyBlock(block);
                block.SetTexture(MaskId, Texture2D.blackTexture); target.SetPropertyBlock(block);
            }
            foreach (var material in replacements.Keys) DestroyOwned(material);
            replacements.Clear(); selectedSlots.Clear();
            DestroyOwned(probeObject); DestroyOwned(mask); DestroyOwned(overlayMaterial);
            probe = null; probeObject = null; mask = null; data = null; overlayMaterial = null; standIn = null; dirty = completed = false; tier = 0;
        }
        static void DestroyOwned(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj); else DestroyImmediate(obj);
        }
    }
}
