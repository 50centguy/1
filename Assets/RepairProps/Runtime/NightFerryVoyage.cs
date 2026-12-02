using System;

namespace BorderRepair.RepairProps
{
    // Positions are in LCD units. Progress is independent of scene time and resets per voyage.
    public sealed class NightFerryVoyage
    {
        public enum Phase { Sailing, Docked, Grounded }
        public const float Harbour = 210;
        public const float PierStart = 187;
        public const float PierX = 61;
        public const float PierHalfWidth = 10;
        public const int Marks = 5;
        public float X { get; private set; }
        public float Distance { get; private set; }
        public float Speed { get; private set; }
        public int Hull { get; private set; }
        public int Passed { get; private set; }
        public Phase State { get; private set; }

        public static float MarkDistance(int index) => 25 + 34 * index;
        public static float Channel(int index) => index % 2 == 0 ? 34 + index * 2 : 64 - index;

        public void Launch()
        {
            X = 48;
            Distance = 0;
            Speed = 4;
            Hull = 3;
            Passed = 0;
            State = Phase.Sailing;
        }

        public void Sail(float seconds, float rudder, bool brake)
        {
            if (State != Phase.Sailing || seconds <= 0) return;
            float step = Math.Min(seconds, .1f);
            float targetSpeed = brake ? 1.5f : 5;
            Speed += Math.Sign(targetSpeed - Speed) * Math.Min(Math.Abs(targetSpeed - Speed), 4 * step);
            X = Math.Max(8, Math.Min(88, X + Math.Max(-1, Math.Min(1, rudder)) * step * 23));
            Distance += Speed * step;
            if (Passed < Marks && Distance >= MarkDistance(Passed))
            {
                if (Math.Abs(X - Channel(Passed)) > 10) Hull--;
                Passed++;
                if (Hull == 0) State = Phase.Grounded;
            }
            if (Distance >= Harbour && State == Phase.Sailing)
                State = Math.Abs(X - PierX) <= PierHalfWidth && Speed <= 2.1f ? Phase.Docked : Phase.Grounded;
        }
    }
}
