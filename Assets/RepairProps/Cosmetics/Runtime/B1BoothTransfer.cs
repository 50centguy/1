using System;
using System.Linq;
using BorderRepair.Controls;
using BorderRepair.Core;
using BorderRepair.TwoNight;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BorderRepair.RepairProps.Cosmetics
{
    [DisallowMultipleComponent]
    public sealed class B1BoothTransfer : MonoBehaviour
    {
        public enum TransferPhase { Bench, ToBooth, Booth, ToBench }
        public TransferPhase Phase { get; private set; }
        public bool AtBooth => Phase == TransferPhase.Booth;
        public bool Carrying => Phase == TransferPhase.ToBooth || Phase == TransferPhase.ToBench;
        public Camera PaintCamera { get; private set; }

        CosmeticController owner;
        UnifiedClinicDirector clinic;
        B1CornerWorkshop workshop;
        GameObject item;
        Transform benchParent;
        Vector3 benchLocalPosition, benchLocalScale;
        Bounds matArea;
        Quaternion benchLocalRotation;
        Renderer[] visuals;
        Collider[] colliders;
        bool[] enabledOnBench;
        RepairPropBenchPresentation pausedPresentation;
        readonly RaycastHit[] placementHits = new RaycastHit[16];
        string outboundHint;
        float yaw, tilt;
        bool rotating;
        ClinicCallRuntime boothCall;
        GameObject callCanvas;
        AudioSource pausedRing;
        bool restoreCallUpdates, restoreCallCanvas;

        bool CurrentOrder => owner != null && owner.isActiveAndEnabled && clinic != null && clinic.Initialized &&
            clinic.State != null && clinic.State.phase == TwoNightPhase.Night1Counter &&
            clinic.TradeState == ClinicTradeState.InRepair && owner.Flow != null && !owner.Flow.Completed &&
            owner.Flow.Session != null && owner.Flow.Session == clinic.Station.Session &&
            owner.Flow.Session.Stage == RepairStage.Inspect && owner.Item != null &&
            clinic.Station.Inspector.CurrentItem == owner.Flow.gameObject;

        bool SafeToMove => CurrentOrder && owner.Flow.GetState("power") == 0 &&
            owner.Flow.GetState("fixture") == 0 && owner.Flow.IsAssembled && !clinic.Station.InputLocked;

        public bool CanTakeFromBench => isActiveAndEnabled && Phase == TransferPhase.Bench && SafeToMove &&
            workshop != null && workshop.Turntable != null && !owner.IsVR && clinic.ConsoleOpen &&
            !clinic.Carrying && !clinic.Station.BenchInputOccupied && !clinic.Counter.DialogueVisible &&
            clinic.Station.Inspector.isActiveAndEnabled && clinic.Station.Inspector.InteractionEnabled &&
            owner.Flow.transform.parent == clinic.Station.Inspector.ItemAnchor &&
            owner.Flow.GetComponent<RepairPropBenchPresentation>()?.IsAnimating != true;

        void Awake()
        {
            owner = GetComponent<CosmeticController>();
            if (owner == null || owner.IsVR || gameObject.scene.path != RepairBenchV2Runtime.PlayableClinicPath ||
                UnityEngine.XR.XRSettings.isDeviceActive) { enabled = false; return; }
            Bind();
        }

        void Bind()
        {
            clinic = owner.Clinic;
            var bench = RepairBenchV2Runtime.Current;
            if (bench != null && bench.gameObject.scene == gameObject.scene)
                workshop = bench.GetComponent<B1CornerWorkshop>();
        }

        public bool TakeFromBench()
        {
            if (!CanTakeFromBench) return false;
            var current = owner.Flow.gameObject;
            if (!clinic.BeginWorkSurfaceTransfer(current)) return false;
            item = current;
            var presentation = item.GetComponent<RepairPropBenchPresentation>();
            if (presentation != null && presentation.enabled)
            {
                pausedPresentation = presentation;
                presentation.enabled = false;
            }
            var t = item.transform;
            benchParent = t.parent;
            benchLocalPosition = t.localPosition;
            benchLocalRotation = t.localRotation;
            benchLocalScale = t.localScale;
            visuals = item.GetComponentsInChildren<Renderer>(true)
                .Where(r => r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
            var mat = RepairBenchV2Runtime.Current.Bench.GetComponentsInChildren<MeshRenderer>()
                .FirstOrDefault(r => r.name == "BV2_Mat");
            var matCenter = mat != null ? mat.bounds.center : VisibleBounds().center;
            matCenter.y = clinic.BenchTopWorldY + .035f;
            var matSize = mat != null ? mat.bounds.size : new Vector3(.48f, 0f, .44f);
            matSize.y = .16f;
            matArea = new Bounds(matCenter, matSize);
            colliders = item.GetComponentsInChildren<Collider>(true);
            enabledOnBench = Array.ConvertAll(colliders, c => c.enabled);
            outboundHint = "将" + clinic.Station.Session.CurrentCase.itemName + "带到转角涂装台，对准转盘";
            Carry(TransferPhase.ToBooth);
            return true;
        }

        public bool TakeFromBooth()
        {
            if (!AtBooth || !SafeToMove || owner.Flow.gameObject != item) return false;
            owner.SetMode(CosmeticMode.Off);
            owner.Item.EndStroke();
            PaintCamera.enabled = false;
            ResumeCall();
            clinic.SetWorkSurfaceCloseup(false);
            Carry(TransferPhase.ToBench);
            return true;
        }

        void Carry(TransferPhase phase)
        {
            SetColliders(false);
            var eye = clinic.WalkingEye;
            var t = item.transform;
            t.SetParent(eye, true);
            t.localRotation = benchLocalRotation;
            t.position += eye.TransformPoint(new Vector3(.13f, -.25f, .53f)) - VisibleBounds().center;
            Phase = phase;
            rotating = false;
        }

        void SetColliders(bool restore)
        {
            for (int i = 0; i < colliders.Length; i++)
                if (colliders[i] != null) colliders[i].enabled = restore && enabledOnBench[i];
        }

        Vector3 PlatterTop
        {
            get
            {
                var bounds = workshop.Turntable.bounds;
                // The thin inset sits 2.5 mm above the turntable mesh.
                return new Vector3(bounds.center.x, bounds.max.y + .003f + workshop.SpraySeatHeight, bounds.center.z);
            }
        }

        bool AimedAtDestination()
        {
            if (!Carrying || !clinic.CanAimAtWorkSurface || workshop == null || workshop.Turntable == null) return false;
            var carrier = workshop.UniversalCarrier != null
                ? workshop.UniversalCarrier.bounds
                : workshop.Turntable.bounds;
            var area = Phase == TransferPhase.ToBench ? matArea :
                new Bounds(new Vector3(carrier.center.x, PlatterTop.y + .035f - workshop.SpraySeatHeight, carrier.center.z),
                    new Vector3(Mathf.Max(.36f, carrier.size.x - .018f), .14f,
                        Mathf.Max(.36f, carrier.size.z - .018f)));
            var eye = clinic.WalkingEye;
            var ray = new Ray(eye.position, eye.forward);
            if (!area.IntersectRay(ray, out float distance) || distance > clinic.WalkingReach) return false;
            // The carried colliders are off. Ignore the walker's own capsule; real
            // furniture between the eye and the landing surface occludes the interaction.
            var hits = placementHits;
            int count = Physics.RaycastNonAlloc(ray, hits, distance, ~0, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.RaycastAll(ray, distance, ~0, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            for (int i = 0; i < count; i++)
                if (!(hits[i].collider is CharacterController) && hits[i].distance + .015f < distance) return false;
            return true;
        }

        public bool TryPlace()
        {
            if (!Carrying || !SafeToMove || owner.Flow.gameObject != item || !AimedAtDestination()) return false;
            if (Phase == TransferPhase.ToBench) { Finish(true); return true; }

            // Parent to the stationary booth, outside the scaled cylinder transform.
            item.transform.SetParent(workshop.PaintBooth, true);
            // The booth opens toward its local -Z.
            yaw = 0f;
            tilt = 0f;
            SeatOnPlatter();
            SetColliders(true);
            if (PaintCamera == null)
            {
                var host = new GameObject("B1 booth paint camera");
                host.transform.SetParent(transform, false);
                PaintCamera = host.AddComponent<Camera>();
            }
            PaintCamera.CopyFrom(clinic.RoomCamera);
            PaintCamera.fieldOfView = 44f;
            PaintCamera.nearClipPlane = .015f;
            var bounds = VisibleBounds();
            float radius = Mathf.Max(.09f, bounds.extents.magnitude);
            float halfFov = Mathf.Min(PaintCamera.fieldOfView, Camera.VerticalToHorizontalFieldOfView(
                PaintCamera.fieldOfView, Mathf.Max(.1f, PaintCamera.aspect))) * .5f * Mathf.Deg2Rad;
            float range = radius * 1.12f / Mathf.Sin(halfFov);
            var direction = workshop.PaintBooth.TransformDirection(new Vector3(0f, .32f, -1f)).normalized;
            PaintCamera.transform.SetPositionAndRotation(bounds.center + direction * range, Quaternion.LookRotation(-direction));
            Phase = TransferPhase.Booth;
            clinic.ShowWorkSurfaceHint(null);
            HoldCall();
            clinic.SetWorkSurfaceCloseup(true);
            PaintCamera.enabled = true;
            return true;
        }

        void HoldCall()
        {
            var calls = ClinicCallRuntime.Current;
            if (calls == null || calls.gameObject.scene != gameObject.scene || calls.Card == null) return;
            var canvas = calls.Card.GetComponentInParent<Canvas>(true);
            if (canvas == null) return;
            boothCall = calls;
            callCanvas = canvas.gameObject;
            restoreCallUpdates = calls.enabled;
            restoreCallCanvas = callCanvas.activeSelf;
            calls.enabled = false; // hold the current line or choice, including its keyboard handler
            callCanvas.SetActive(false);
            var audio = calls.GetComponent<AudioSource>();
            if (audio != null && audio.isPlaying) { pausedRing = audio; audio.Pause(); }
        }

        void ResumeCall()
        {
            if (callCanvas != null && restoreCallCanvas) callCanvas.SetActive(true);
            if (boothCall != null && restoreCallUpdates) boothCall.enabled = true;
            if (pausedRing != null) pausedRing.UnPause();
            boothCall = null;
            callCanvas = null;
            pausedRing = null;
        }

        Bounds VisibleBounds()
        {
            var result = new Bounds(item.transform.position, Vector3.zero);
            bool found = false;
            foreach (var r in visuals)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || r.forceRenderingOff) continue;
                if (found) result.Encapsulate(r.bounds);
                else { result = r.bounds; found = true; }
            }
            return result;
        }

        void SeatOnPlatter()
        {
            var t = item.transform;
            t.rotation = workshop.PaintBooth.rotation * Quaternion.Euler(tilt, yaw, 0f);
            var bounds = VisibleBounds();
            t.position += PlatterTop - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            Physics.SyncTransforms();
        }

        bool brushRaised;
        void LateUpdate()
        {
            if(workshop==null || owner==null) return;
            if(AtBooth && owner.Mode==CosmeticMode.Spray && PaintCamera!=null)
            {
                var ray=PaintCamera.ScreenPointToRay(BorderRepair.Controls.RepairInput.PointerPosition);
                if(owner.TryHit(ray,1.25f,null,out var hit))
                {
                    workshop.PoseAirbrush(PaintCamera,hit.point);
                    brushRaised=true;
                }
            }
            else if(brushRaised)
            {
                workshop.PoseAirbrush(null,null);
                brushRaised=false;
            }
        }

        void Update()
        {
            if (Phase == TransferPhase.Bench)
            {
                if (clinic == null || workshop == null) Bind();
                return;
            }
            if (!CurrentOrder || owner.Flow.gameObject != item || workshop == null || workshop.Turntable == null)
            {
                Finish(true);
                return;
            }
            if (Carrying)
            {
                bool aimed = AimedAtDestination();
                string hint = Phase == TransferPhase.ToBench
                    ? (aimed ? "E  放回维修台" : "带回维修台，对准绿色工作垫")
                    : (aimed ? "E  放到喷涂转台" : outboundHint);
                clinic.ShowWorkSurfaceHint(hint);
                if (aimed && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame) TryPlace();
                return;
            }
            if (RepairInput.RightPressed) rotating = !RepairInput.PointerOverUI;
            if (!RepairInput.RightHeld) rotating = false;
            if (rotating && RepairInput.PointerDelta.sqrMagnitude > 0f)
            {
                yaw -= RepairInput.PointerDelta.x * .3f;
                tilt = Mathf.Clamp(tilt + RepairInput.PointerDelta.y * .3f, -65f, 65f);
                SeatOnPlatter();
            }
        }

        void Finish(bool resumeRepair)
        {
            if (Phase == TransferPhase.Bench) return;
            if (owner != null && owner.Mode != CosmeticMode.Off) owner.SetMode(CosmeticMode.Off);
            if (PaintCamera != null) PaintCamera.enabled = false;
            ResumeCall();
            bool same = item != null && clinic != null && clinic.Station != null && clinic.Station.Inspector != null &&
                clinic.Station.Inspector.CurrentItem == item;
            if (item != null)
            {
                SetColliders(true);
                if (benchParent != null)
                {
                    var t = item.transform;
                    t.SetParent(benchParent, false);
                    t.localPosition = benchLocalPosition;
                    t.localRotation = benchLocalRotation;
                    t.localScale = benchLocalScale;
                }
            }
            Phase = TransferPhase.Bench;
            rotating = false;
            if (pausedPresentation != null) pausedPresentation.enabled = true;
            pausedPresentation = null;
            if (clinic != null && clinic.gameObject.scene.isLoaded)
                clinic.EndWorkSurfaceTransfer(resumeRepair && same && clinic.isActiveAndEnabled);
            item = null;
            benchParent = null;
            colliders = null;
            enabledOnBench = null;
            visuals = null;
        }

        void OnDisable()
        {
            if(brushRaised && workshop!=null) workshop.PoseAirbrush(null,null);
            brushRaised=false;
            Finish(true);
        }
        void OnDestroy()
        {
            if (PaintCamera != null) Destroy(PaintCamera.gameObject);
        }
    }
}
