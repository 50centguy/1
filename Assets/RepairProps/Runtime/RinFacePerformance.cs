using UnityEngine;

namespace BorderRepair.RepairProps
{
    // The rigged head has continuous shapes; the older clinic characters use a face sheet.
    internal sealed class RinFacePerformance
    {
        readonly SkinnedMeshRenderer skin;
        readonly int focusIndex, blinkIndex, easeIndex;
        readonly int openIndex, roundIndex, glanceIndex;
        float focus, blink, ease, speechConcern, speechGlance;
        bool handling;

        RinFacePerformance(SkinnedMeshRenderer skin, int focusIndex, int blinkIndex, int easeIndex)
        {
            this.skin = skin;
            this.focusIndex = focusIndex;
            this.blinkIndex = blinkIndex;
            this.easeIndex = easeIndex;
            openIndex = skin.sharedMesh.GetBlendShapeIndex("RinSpeakOpen");
            glanceIndex = skin.sharedMesh.GetBlendShapeIndex("RinGlanceDown");
            roundIndex = skin.sharedMesh.GetBlendShapeIndex("RinSpeakRound");
        }

        public static RinFacePerformance FindOn(ClinicNpc npc)
        {
            foreach (var skin in npc.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var mesh = skin.sharedMesh;
                if (mesh == null || mesh.blendShapeCount == 0) continue;
                int focus = mesh.GetBlendShapeIndex("RinFocus");
                int blink = mesh.GetBlendShapeIndex("RinBlink");
                int ease = mesh.GetBlendShapeIndex("RinEase");
                if (focus >= 0 && blink >= 0 && ease >= 0)
                    return new RinFacePerformance(skin, focus, blink, ease);
            }
            return null;
        }

        public void SetHandling(float focus, float blink, float ease)
        {
            handling = true;
            this.focus = focus;
            this.blink = blink;
            this.ease = ease;
            Apply(blink);
        }

        public void FinishHandling() => handling = false;

        public void Tick(float idleBlink)
        {
            if (handling) return;
            focus = Mathf.MoveTowards(focus, 0f, 3f * Time.deltaTime);
            blink = Mathf.MoveTowards(blink, 0f, 8f * Time.deltaTime);
            ease = Mathf.MoveTowards(ease, 0f, .85f * Time.deltaTime);
            Apply(Mathf.Max(blink, idleBlink));
        }

        public void SetSpeech(float open, float round, float concern, float glance)
        {
            if (openIndex >= 0) skin.SetBlendShapeWeight(openIndex, 100f * open);
            if (roundIndex >= 0) skin.SetBlendShapeWeight(roundIndex, 100f * round);
            speechConcern = concern;
            speechGlance = glance;
        }

        void Apply(float closure)
        {
            if (glanceIndex >= 0) skin.SetBlendShapeWeight(glanceIndex, 100f * speechGlance * (1f - closure));
            skin.SetBlendShapeWeight(focusIndex, 100f * Mathf.Max(focus, speechConcern) * (1f - closure));
            skin.SetBlendShapeWeight(blinkIndex, 100f * closure);
            skin.SetBlendShapeWeight(easeIndex, 100f * ease);
        }
    }
}
