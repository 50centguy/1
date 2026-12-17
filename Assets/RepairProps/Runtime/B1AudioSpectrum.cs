using UnityEngine;

namespace BorderRepair.RepairProps
{
    [DisallowMultipleComponent]
    public sealed class B1AudioSpectrum : MonoBehaviour
    {
        static readonly int Reactive = Shader.PropertyToID("_Reactive");
        static readonly int BandsLow = Shader.PropertyToID("_BandsLow");
        static readonly int BandsHigh = Shader.PropertyToID("_BandsHigh");
        static readonly int ProjectorX = Shader.PropertyToID("_ProjectorX");
        static readonly int ProjectorY = Shader.PropertyToID("_ProjectorY");
        static readonly int ProjectorUp = Shader.PropertyToID("_ProjectorUp");
        static readonly int[] EdgesHz = { 45, 180, 420, 900, 1800, 3600, 6400, 14000 };

        readonly float[] left = new float[1024], right = new float[1024];
        readonly float[] levels = new float[7];
        MeshRenderer display;
        MaterialPropertyBlock properties;
        float lastSample;

        void Awake()
        {
            display = GetComponentInChildren<MeshRenderer>();
            properties = new MaterialPropertyBlock();
        }

        void LateUpdate()
        {
            float now = Time.unscaledTime;
            float elapsed = now - lastSample;
            if (elapsed < 1f / 30f) return;
            lastSample = now;

            bool audible = !AudioListener.pause && AudioListener.volume > 0f;
            bool stereo = AudioSettings.speakerMode != AudioSpeakerMode.Mono;
            if (audible)
            {
                AudioListener.GetSpectrumData(left, 0, FFTWindow.BlackmanHarris);
                if (stereo) AudioListener.GetSpectrumData(right, 1, FFTWindow.BlackmanHarris);
            }

            float binsPerHz = 2f * left.Length / Mathf.Max(1, AudioSettings.outputSampleRate);
            for (int band = 0; band < levels.Length; band++)
            {
                int lo = Mathf.Clamp(Mathf.CeilToInt(EdgesHz[band] * binsPerHz), 1, left.Length);
                int hi = Mathf.Clamp(Mathf.CeilToInt(EdgesHz[band + 1] * binsPerHz), lo, left.Length);
                float energy = 0;
                if (audible)
                    for (int bin = lo; bin < hi; bin++)
                        energy += Mathf.Max(left[bin] * left[bin], stereo ? right[bin] * right[bin] : 0f);
                float target = Mathf.Clamp01(Mathf.Log10(1f + 110f * Mathf.Sqrt(energy)));
                float rate = target > levels[band] ? 28f : 7f;
                levels[band] = Mathf.Lerp(levels[band], target, 1f - Mathf.Exp(-rate * elapsed));
            }

            var local = transform.worldToLocalMatrix;
            display.GetPropertyBlock(properties);
            properties.SetFloat(Reactive, 1f);
            properties.SetVector(ProjectorX, local.GetRow(0));
            properties.SetVector(ProjectorY, local.GetRow(1));
            properties.SetVector(ProjectorUp, transform.TransformVector(Vector3.up));
            properties.SetVector(BandsLow, new Vector4(levels[0], levels[1], levels[2], levels[3]));
            properties.SetVector(BandsHigh, new Vector4(levels[4], levels[5], levels[6], 0));
            display.SetPropertyBlock(properties);
        }
    }
}
