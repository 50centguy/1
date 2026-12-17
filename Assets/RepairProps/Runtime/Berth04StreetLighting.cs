using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    internal static class Berth04StreetLighting
    {
        // Centre of the downward-facing luminous oval in the Lamp1 mesh, in prefab space.
        // The pole, arm and lens share a single non-readable mesh in a player build.
        static readonly Vector3 LensCentre = new(.009f, 5.053f, .463f);
        static readonly int BeamOffset = Shader.PropertyToID("_SourceOffsetWS");
        static readonly int KitEmissionSwitch = Shader.PropertyToID("Boolean_67F30514");

        internal static void Apply(Scene district)
        {
            var fixtures = new List<Transform>();
            var lights = new List<Light>();
            var cones = new List<MeshRenderer>();
            var ballasts = new List<DistrictMotion.Lamp>();
            foreach (var root in district.GetRootGameObjects())
            {
                foreach (var motion in root.GetComponentsInChildren<DistrictMotion>())
                    ballasts.AddRange(motion.lamps);
                foreach (var node in root.GetComponentsInChildren<Transform>())
                {
                    switch (node.name)
                    {
                        case "Lamp standards":
                            foreach (Transform child in node)
                                if (child.name.StartsWith("Lamp1 (kit) - for the light at ", StringComparison.Ordinal))
                                    fixtures.Add(child);
                            break;
                        case "Aged sodium street lamp":
                            if (node.TryGetComponent<Light>(out var light)) lights.Add(light);
                            break;
                        case "Lamp volume - street":
                            if (node.TryGetComponent<MeshRenderer>(out var cone)) cones.Add(cone);
                            break;
                    }
                }
            }

            var block = new MaterialPropertyBlock();
            foreach (var fixture in fixtures)
            {
                var lens = fixture.TransformPoint(LensCentre);
                var lamp = Nearest(lights, lens);
                if (!lamp) continue;
                lamp.transform.position = lens - fixture.up * .025f;

                var cone = Nearest(cones, lens);
                if (cone && cone.sharedMaterial && cone.sharedMaterial.HasProperty(BeamOffset))
                {
                    // A batched cone already has world-space vertices. Displace its entire draw,
                    // retaining the original renderer for portal visibility and ballast animation.
                    var offset = lens - fixture.up * .005f - cone.transform.position;
                    cone.GetPropertyBlock(block);
                    var previous = (Vector3)block.GetVector(BeamOffset);
                    block.SetVector(BeamOffset, offset);
                    cone.SetPropertyBlock(block);
                    var bounds = cone.bounds;
                    bounds.center += offset - previous;
                    cone.bounds = bounds;
                }

                foreach (var ballast in ballasts)
                    if (ballast.light == lamp) BindFlickeringLens(fixture, ballast, block);
            }
        }

        // All eight matching fixtures are within a metre of their legacy light and cone.
        // Keep other pools of light (including the harbour and the patrol) independent.
        static T Nearest<T>(List<T> candidates, Vector3 lens) where T : Component
        {
            T nearest = null;
            float best = 1f;
            foreach (var candidate in candidates)
            {
                float distance = (candidate.transform.position - lens).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = candidate;
            }
            return nearest;
        }

        static void BindFlickeringLens(Transform fixture, DistrictMotion.Lamp ballast, MaterialPropertyBlock block)
        {
            // The kit shader exposes an on/off switch for its emission atlas. Replace only the
            // glowing face on the two failing lamps so DistrictMotion can dim it continuously.
            if (!fixture.TryGetComponent<MeshRenderer>(out var housing) || !housing.sharedMaterial ||
                !housing.sharedMaterial.HasProperty(KitEmissionSwitch)) return;
            for (int i = 0; i < ballast.glows.Length; i++)
            {
                var old = ballast.glows[i];
                if (!old || old.name != "Diffuser" || !old.sharedMaterial) continue;
                var lens = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                lens.name = "Street lamp flickering lens";
                lens.transform.SetParent(fixture, false);
                lens.transform.localPosition = LensCentre - Vector3.up * .002f;
                // Lamp1's recessed oval is 0.166 by 0.380 m before instance scale.
                lens.transform.localScale = new Vector3(.166f, .001f, .380f);
                var collider = lens.GetComponent<Collider>();
                collider.enabled = false;
                UnityEngine.Object.Destroy(collider);
                var face = lens.GetComponent<MeshRenderer>();
                face.sharedMaterial = old.sharedMaterial;
                face.shadowCastingMode = ShadowCastingMode.Off;
                face.receiveShadows = false;
                housing.GetPropertyBlock(block);
                block.SetFloat(KitEmissionSwitch, 0f);
                housing.SetPropertyBlock(block);
                ballast.glows[i] = face;
            }
        }
    }
}
