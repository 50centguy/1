using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace BorderRepair.RepairProps.Cosmetics.Tests
{
    // Captures actual game cameras and the live overlay canvases in a graphics-enabled Play Mode run.
    public sealed class B1CoatingReplay : MonoBehaviour
    {
        Func<Camera> cameraForCurrentStation;
        float nextFrame;
        int frame;
        public static string Folder => Path.Combine(Environment.GetEnvironmentVariable("EXTERIOR_OUT") ??
            Application.temporaryCachePath, "berth04_playable");

        public static B1CoatingReplay Begin(GameObject host, Func<Camera> activeCamera)
        {
            var replay = host.AddComponent<B1CoatingReplay>();
            replay.cameraForCurrentStation = activeCamera;
            replay.enabled = Environment.GetEnvironmentVariable("B1_RECORD_COATING") == "1";
            return replay;
        }

        void LateUpdate()
        {
            if (Time.unscaledTime < nextFrame) return;
            var camera = cameraForCurrentStation?.Invoke();
            if (camera == null || !camera.isActiveAndEnabled) return;
            nextFrame = Time.unscaledTime + .1f;
            SaveFrame(camera, Path.Combine("footage", (++frame).ToString("D5") + ".jpg"), true);
        }

        public static void Shot(Camera camera, string name, bool withUI)
        {
            SaveFrame(camera, Path.HasExtension(name) ? name : name + ".jpg", withUI);
            var recording = FindFirstObjectByType<B1CoatingReplay>();
            if (recording != null && recording.enabled)
                File.AppendAllText(Path.Combine(Folder, "moments.tsv"), $"{recording.frame}\t{name}\n");
        }

        static void SaveFrame(Camera camera, string name, bool withUI)
        {
            var overlays = withUI ? FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .Where(c => c.isRootCanvas && c.enabled && c.renderMode == RenderMode.ScreenSpaceOverlay)
                .Select(c => (canvas:c, previous:c.worldCamera, plane:c.planeDistance)).ToArray()
                : Array.Empty<(Canvas canvas, Camera previous, float plane)>();
            var previousTarget = camera.targetTexture;
            var active = RenderTexture.active;
            // Match the active gameplay viewport, including the live panel's layout.
            int width = Mathf.Max(2, Screen.width), height = Mathf.Max(2, Screen.height);
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var readback = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                foreach (var o in overlays)
                {
                    o.canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    o.canvas.worldCamera = camera;
                    o.canvas.planeDistance = camera.nearClipPlane + .02f;
                }
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                readback.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                readback.Apply();
                var output = Path.Combine(Folder, name);
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                File.WriteAllBytes(output, readback.EncodeToJPG(92));
            }
            finally
            {
                foreach (var o in overlays)
                {
                    o.canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    o.canvas.worldCamera = o.previous;
                    o.canvas.planeDistance = o.plane;
                }
                camera.targetTexture = previousTarget;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Destroy(readback);
                Canvas.ForceUpdateCanvases();
            }
        }
    }
}
