using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    [DisallowMultipleComponent]
    public sealed class B1WorkshopAuthoring : MonoBehaviour
    {
        public const string SurfaceName = "台面与台上设备";
        const string CornerName = "B1 Corner Workshop";

        [SerializeField] Transform previewBench;
        [SerializeField] Transform previewCorner;

        public bool HasPreview => previewBench != null && previewCorner != null;

        public void Configure(Transform bench, Transform corner)
        {
            previewBench = bench;
            previewCorner = corner;
        }

        void Awake()
        {
            // These objects provide editable layouts. The clinic owns the live objects and input.
            gameObject.SetActive(false);
        }

        internal void ApplyToRuntime(Transform runtimeBench, Transform runtimeHost)
        {
            ApplyRoot(previewBench, runtimeBench);
            ApplyRoot(previewCorner, runtimeHost.Find(CornerName));
        }

        internal void ApplyPegboardToRuntime(Transform bench)
        {
            string path = SurfaceName + "/" + B1PegboardLayout.KitPath;
            var saved = previewBench ? previewBench.Find(path) : null;
            var live = bench.Find(path);
            if (saved && live && saved.Find(B1PegboardLayout.RootName))
            {
                live.SetLocalPositionAndRotation(saved.localPosition,saved.localRotation);
                live.localScale = saved.localScale;
                ApplyChildren(saved,live);
            }
        }

        static void ApplyRoot(Transform source, Transform target)
        {
            target.SetPositionAndRotation(source.position, source.rotation);
            ApplyChildren(source, target);
        }

        static void ApplyChildren(Transform source, Transform target)
        {
            // Some rigs have same-named parts, such as the two booth lamps. Match them in sibling order.
            var matches = target.Cast<Transform>().ToLookup(child => child.name);
            foreach (var siblings in source.Cast<Transform>().GroupBy(child => child.name))
                foreach (var pair in siblings.Zip(matches[siblings.Key], (saved, live) => (saved, live)))
                {
                    var (saved, live) = pair;
                    live.SetLocalPositionAndRotation(saved.localPosition, saved.localRotation);
                    live.localScale = saved.localScale;
                    if (saved.TryGetComponent<Light>(out var authoredLight) && live.TryGetComponent<Light>(out var light))
                    {
                        light.enabled = authoredLight.enabled;
                        light.color = authoredLight.color;
                        light.colorTemperature = authoredLight.colorTemperature;
                        light.useColorTemperature = authoredLight.useColorTemperature;
                        light.intensity = authoredLight.intensity;
                        light.range = authoredLight.range;
                        light.spotAngle = authoredLight.spotAngle;
                        light.innerSpotAngle = authoredLight.innerSpotAngle;
                    }
                    ApplyChildren(saved, live);
                }
        }

        public static B1WorkshopAuthoring FindInScene(Scene scene) =>
            scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<B1WorkshopAuthoring>(true))
                .FirstOrDefault(workshop => workshop != null);
    }
}
