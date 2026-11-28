using System.Collections;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    public sealed partial class RepairPropBenchPresentation
    {
        Part flippingCover;
        Part serviceCover;
        Quaternion closedChassisRotation;
        Quaternion openChassisRotation;
        Vector3 restingCoverPosition;
        Quaternion restingCoverRotation;
        public bool IsFlippingReceiverCover => flippingCover != null;

        public bool ReceiverRestorationBench => clinic != null && clinic.gameObject.scene.path == RepairBenchV2Runtime.PlayableClinicPath &&
            flow.Definition.kind == RepairPropKind.Receiver && flow.Session?.CaseIndex == 0;

        void SetUpChassisRest()
        {
            if (!ReceiverRestorationBench) return;
            serviceCover = parts.Find(p => p.node.objectName == "RX_RearCover");
            closedChassisRotation = transform.localRotation;
            var boardNormal = closedChassisRotation * Vector3.back;
            openChassisRotation = Quaternion.FromToRotation(boardNormal, Vector3.up) * closedChassisRotation;
        }

        void SettleChassisOnCradle()
        {
            if (serviceCover == null) return;
            // The inspector rotates its parent anchor while the player handles the receiver.
            // Change only the resting pose, letting the inspector keep the base on its support.
            var target = serviceCover.removed ? openChassisRotation : closedChassisRotation;
            transform.localRotation = Quaternion.RotateTowards(transform.localRotation, target, 105f * Time.unscaledDeltaTime);
        }

        public bool CanFlipReceiverCover
        {
            get
            {
                if (!ReceiverRestorationBench || !OnBench || !laidOut || flippingCover != null ||
                    !clinic.ConsoleOpen || clinic.Station.InputLocked || clinic.Counter.DialogueVisible) return false;
                var bridge = GetComponent<RepairPropStationBridge>();
                if (!bridge.WorkspaceVisible || bridge.Gesture?.Busy == true || bridge.ContextPanel?.AppearanceOpen == true ||
                    RepairBenchV2Runtime.Current?.Manual?.ReaderOpen == true || RepairPropLauncher.Current?.MenuOpen == true ||
                    ClinicCallRuntime.Current?.Active == true) return false;
                return (bridge.CanInteract || clinic.Station.CleaningActive) &&
                    parts.Exists(p => p.node.objectName == "RX_RearCover" && p.removed && !p.moving);
            }
        }

        public bool TryFlipReceiverCover()
        {
            if (!CanFlipReceiverCover) return false;
            var cover = parts.Find(p => p.node.objectName == "RX_RearCover");
            StartCoroutine(TurnOver(cover));
            return true;
        }

        IEnumerator TurnOver(Part cover)
        {
            flippingCover = cover;
            SetCoverProbeResting(cover, false);
            restingCoverRotation = cover.parkedRotation;
            restingCoverPosition = cover.parkedPosition;
            var footprint = VisualBounds(cover.visuals);
            var axis = footprint.size.x >= footprint.size.z ? Vector3.right : Vector3.forward;
            float elapsed = 0;
            while (flippingCover == cover && OnBench && cover.removed && !cover.moving)
            {
                float t = Mathf.SmoothStep(0, 1, Mathf.Clamp01(elapsed / .36f));
                cover.proxy.rotation = Quaternion.AngleAxis(180 * t, axis) * restingCoverRotation;
                var bounds = VisualBounds(cover.visuals);
                // Support the part on its current lowest edge throughout the turn.
                var center = new Vector3(footprint.center.x, footprint.min.y + bounds.extents.y, footprint.center.z);
                cover.proxy.position += center - bounds.center;
                cover.parkedPosition = cover.proxy.position;
                cover.parkedRotation = cover.proxy.rotation;
                if (t >= 1)
                {
                    flippingCover = null;
                    SetCoverProbeResting(cover, true);
                    yield break;
                }
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
            CancelCoverFlip();
        }

        static void SetCoverProbeResting(Part cover, bool resting)
        {
            for (int i = 0; i < cover.surfaces.Length; i++)
                if (cover.surfaces[i] != null) cover.surfaces[i].SetVisualStandIn(cover.visuals[i], resting);
        }

        void CancelCoverFlip()
        {
            if (flippingCover == null) return;
            flippingCover.parkedPosition = restingCoverPosition;
            flippingCover.parkedRotation = restingCoverRotation;
            flippingCover = null;
        }
    }
}
