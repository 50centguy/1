#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;

namespace BorderRepair.RepairProps.UI.Tests
{
    // Captures the enabled room listener's rendered mix in the graphical Play Mode run.
    public sealed class ReceiverDeliveryAudioProbe : MonoBehaviour
    {
        readonly object gate = new object();
        float[] samples;
        int count, sampleRate;

        public void Begin()
        {
            sampleRate = AudioSettings.outputSampleRate;
            lock (gate) samples = new float[sampleRate * 12];
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            lock (gate)
            {
                if (samples == null) return;
                for (int frame = 0; frame < data.Length && count < samples.Length; frame += channels)
                {
                    float mixed = 0;
                    for (int channel = 0; channel < channels; channel++) mixed += data[frame + channel];
                    samples[count++] = mixed / channels;
                }
            }
        }

        public float[] SaveAndMeasure(string path)
        {
            float[] captured;
            lock (gate)
            {
                captured = new float[count];
                Array.Copy(samples, captured, count);
                samples = null;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            using (var file = new BinaryWriter(File.Create(path)))
            {
                file.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                file.Write(36 + captured.Length * 2);
                file.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                file.Write(16);
                file.Write((short)1);
                file.Write((short)1);
                file.Write(sampleRate);
                file.Write(sampleRate * 2);
                file.Write((short)2);
                file.Write((short)16);
                file.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                file.Write(captured.Length * 2);
                foreach (float sample in captured) file.Write((short)Mathf.RoundToInt(Mathf.Clamp(sample, -1, 1) * 32767));
            }

            // Measure energy in the received carrier, separating the signal from ambient room sound.
            int step = Mathf.Max(1, sampleRate / 100);
            var strength = new float[captured.Length / step];
            float peak = 0;
            for (int window = 0; window < strength.Length; window++)
            {
                float real = 0, imag = 0;
                for (int i = 0; i < step; i++)
                {
                    float phase = 2f * Mathf.PI * 1380f * i / sampleRate;
                    float sample = captured[window * step + i];
                    real += Mathf.Cos(phase) * sample;
                    imag += Mathf.Sin(phase) * sample;
                }
                strength[window] = Mathf.Sqrt(real * real + imag * imag) / step;
                peak = Mathf.Max(peak, strength[window]);
            }
            var lengths = new System.Collections.Generic.List<float>();
            int run = 0;
            for (int i = 0; i <= strength.Length; i++)
            {
                if (i < strength.Length && strength[i] >= Mathf.Max(.003f, peak * .32f)) { run++; continue; }
                if (run >= 4) lengths.Add((float)(run * step) / sampleRate);
                run = 0;
            }
            return lengths.ToArray();
        }
    }
}
#endif
