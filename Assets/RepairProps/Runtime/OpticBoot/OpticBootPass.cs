using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace BorderRepair.RepairProps
{
    /// <summary>The broken picture behind the boot screen: one full-screen pass after the PS2 look, added to a single camera
    /// for the frames that need it. Nothing is written to the renderer asset.</summary>
    public sealed class OpticBootPass : ScriptableRenderPass, System.IDisposable
    {
        static readonly int Clock = Shader.PropertyToID("_Clock"), Amount = Shader.PropertyToID("_Amount"), Mosaic = Shader.PropertyToID("_Mosaic"),
            Mono = Shader.PropertyToID("_Mono"), Code = Shader.PropertyToID("_Code"), Gain = Shader.PropertyToID("_Gain");
        Material material;

        public OpticBootPass()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing + 1;
            requiresIntermediateTexture = true;
            var shader = Resources.Load<Shader>("BorderRepairCyber/OpticBootWorld");
            if (shader != null && shader.isSupported) material = new Material(shader) { name = "Optic boot world", hideFlags = HideFlags.HideAndDontSave };
        }

        /// <summary>Loads this frame's numbers; false when the picture is clean and the pass is not needed.</summary>
        public bool Set(float clock, OpticBootView view)
        {
            if (material == null || clock < OpticBootView.Reveal) return false;
            if (view.WorldAmount <= .001f && view.WorldMono <= .001f && view.WorldCode <= .001f && view.WorldMosaic <= 1.01f) return false;
            material.SetFloat(Clock, clock);
            material.SetFloat(Amount, view.WorldAmount);
            material.SetFloat(Mosaic, view.WorldMosaic);
            material.SetFloat(Mono, view.WorldMono);
            material.SetFloat(Code, view.WorldCode);
            material.SetFloat(Gain, view.WorldGain);
            return true;
        }

        public void AddTo(Camera camera) => camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            if (material == null || resources.isActiveTargetBackBuffer) return;
            var source = resources.activeColorTexture;
            var desc = graph.GetTextureDesc(source);
            desc.name = "_OpticBootWorld"; desc.clearBuffer = false; desc.depthBufferBits = 0; desc.msaaSamples = MSAASamples.None;
            var target = graph.CreateTexture(desc);
            graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, target, material, 0), "Optic boot world");
            resources.cameraColor = target;
        }

        public void Dispose()
        {
            CoreUtils.Destroy(material);
            material = null;
        }
    }
}
