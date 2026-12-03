using System;

namespace BorderRepair.RepairProps
{
    /// <summary>
    /// When each beat of the link into the operating table plays. No picture in here: the view draws whatever <see cref="T"/>
    /// says, so the beats can be redrawn without touching this.
    ///   the first link of the visit: the whole of it; any later link: the same beats without the hands.
    ///   any key or click: straight on to the table's camera. Esc: out again, back in the room.
    /// </summary>
    public sealed class SurgeryLinkClock
    {
        public enum State { Idle, Linking, Linked, Leaving }

        // Beats (s), the ones of the preview.
        public const float In = 2.10f, Drop = 2.20f, Dark = 2.72f, Feed = 5.45f, Lock = 6.55f, Control = 7.85f, Out = 9.10f, Back = 9.62f, End = 11.0f;
        /// <summary>The click that opened the link is not a key to skip it.</summary>
        public const float Deaf = .35f;
        // Later links: seconds -> beat. From the eyes shut it goes straight on to the table's camera: no hands.
        static readonly float[] ShortAt = { 0, .62f, .95f, .95f, 1.62f, 2.30f }, ShortTo = { 1.12f, 2.12f, Dark, Feed, Lock, Control };

        public State Now { get; private set; }
        /// <summary>The beat to draw.</summary>
        public float T { get; private set; }
        /// <summary>This link leaves the hands out (a later one).</summary>
        public bool Short { get; private set; }
        public bool Skipped { get; private set; }
        /// <summary>A first link has been gone through in this visit, skipped or not. Leaving halfway does not count.</summary>
        public bool Seen { get; private set; }
        /// <summary>The table takes the pointer and the keys only now.</summary>
        public bool HasControl => Now == State.Linked;
        /// <summary>No link shows the hands: from the eyes shut straight on to the table's camera.</summary>
        public bool NoHands { get; set; }

        float elapsed;

        /// <summary>A new patient: the next link is a first one again.</summary>
        public void Reset() { Now = State.Idle; T = elapsed = 0; Seen = Short = Skipped = false; }

        /// <summary>Cut off (the close-up was closed from elsewhere).</summary>
        public void Cancel() => Now = State.Idle;

        public void Begin()
        {
            Now = State.Linking;
            Short = Seen;
            Skipped = false;
            elapsed = 0;
            T = Short ? ShortTo[0] : 0;
        }

        /// <summary>Esc, or the operation is over. Out of the room's own eyes nothing has happened yet: just stop.</summary>
        public void Leave()
        {
            if (Now == State.Idle || Now == State.Leaving) return;
            if (Now == State.Linking && T < In) { Now = State.Idle; return; }
            // Linked with the eyes shut and no picture yet: there is no picture to close.
            T = Now == State.Linking && T < Feed ? Back : Out;
            Now = State.Leaving;
        }

        /// <param name="key">Any key or click went down this frame (Esc is Leave).</param>
        public void Tick(float dt, bool key)
        {
            if (Now == State.Linking)
            {
                elapsed += dt;
                if (key && elapsed > Deaf) Skipped = true;
                T = Short ? Along(elapsed) : T + dt;
                if (Skipped) T = Jump(T, dt);
                if (NoHands && T >= Dark && T < Feed) T = Feed;
                if (Short && Skipped) elapsed = Math.Max(elapsed, Before(T));
                if (T >= Control) { T = Control; Now = State.Linked; Seen = true; }
            }
            else if (Now == State.Leaving)
            {
                T += dt;
                if (T >= End) { T = End; Now = State.Idle; }
            }
        }

        // Skipping never cuts the picture: the eyes still shut, then the table's camera opens.
        static float Jump(float t, float dt)
        {
            if (t < Drop) return Drop;
            if (t >= Dark && t < Feed) return Feed;
            return t + dt;
        }

        static float Along(float s)
        {
            for (int i = 1; i < ShortAt.Length; i++)
                if (s <= ShortAt[i]) return ShortTo[i - 1] + (ShortTo[i] - ShortTo[i - 1]) * (s - ShortAt[i - 1]) / (ShortAt[i] - ShortAt[i - 1]);
            return Control;
        }

        static float Before(float t)
        {
            for (int i = 1; i < ShortTo.Length; i++)
                if (t <= ShortTo[i]) return ShortAt[i - 1] + (ShortAt[i] - ShortAt[i - 1]) * Math.Max(0, t - ShortTo[i - 1]) / (ShortTo[i] - ShortTo[i - 1]);
            return ShortAt[ShortAt.Length - 1];
        }
    }
}
