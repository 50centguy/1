using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace BorderRepair.RepairProps
{
    /// <summary>What the link does to the picture itself: one full-screen pass after the PS2 look, added to one camera for
    /// the frames that need it (the same way as OpticBootPass). Nothing is written to the renderer asset.</summary>
    internal sealed class SurgeryLinkPass : ScriptableRenderPass, System.IDisposable
    {
        static readonly int GreyId = Shader.PropertyToID("_Grey"), BleedId = Shader.PropertyToID("_Bleed"), BlurId = Shader.PropertyToID("_Blur"),
            EdgeId = Shader.PropertyToID("_BlurEdge"), SeatId = Shader.PropertyToID("_Seat"), ToneId = Shader.PropertyToID("_Tone"), GainId = Shader.PropertyToID("_Gain");
        Material material;

        /// <summary>Colour going out of the picture from the right, how far it has spread, the blur, the flash of the contact,
        /// the table camera's amber, and its exposure.</summary>
        public float Grey, Bleed, Blur, BlurEdge, Seat, Tone, Gain = 1;

        public SurgeryLinkPass()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing + 1;
            requiresIntermediateTexture = true;
            var shader = Resources.Load<Shader>("BorderRepairCyber/SurgeryLinkWorld");
            if (shader != null && shader.isSupported) material = new Material(shader) { name = "Surgery link world", hideFlags = HideFlags.HideAndDontSave };
        }

        public void AddTo(Camera camera)
        {
            if (material == null) return;
            if (Grey * Bleed <= .001f && Blur <= .0004f && Seat <= .002f && Tone <= .001f && Mathf.Abs(Gain - 1) <= .002f) return;
            material.SetFloat(GreyId, Grey);
            material.SetFloat(BleedId, Bleed);
            material.SetFloat(BlurId, Blur);
            material.SetFloat(EdgeId, BlurEdge);
            material.SetFloat(SeatId, Seat);
            material.SetFloat(ToneId, Tone);
            material.SetFloat(GainId, Gain);
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            if (material == null || resources.isActiveTargetBackBuffer) return;
            var source = resources.activeColorTexture;
            var desc = graph.GetTextureDesc(source);
            desc.name = "_SurgeryLinkWorld"; desc.clearBuffer = false; desc.depthBufferBits = 0; desc.msaaSamples = MSAASamples.None;
            var target = graph.CreateTexture(desc);
            graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, target, material, 0), "Surgery link world");
            resources.cameraColor = target;
        }

        public void Dispose()
        {
            CoreUtils.Destroy(material);
            material = null;
        }
    }
}
