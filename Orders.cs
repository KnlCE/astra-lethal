using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// What Astra's AI asked of her through Astra Link (<see cref="LethalLink"/>), for
    /// <see cref="LethalBrain"/> to carry out, and where she is, for the tools that need it. Main thread
    /// only. All of it is about HER, on this machine: none of it reaches the game's world.
    /// </summary>
    sealed class Orders
    {
        public enum Mode { Follow, Stay, Come }

        /// <summary>How long she tries to walk up to you before she follows as usual again, seconds.</summary>
        public const float ComeFor = 10f;
        /// <summary>An order outlives a lost Link session (or her tools switched off) this long, seconds:
        /// long enough for a resume, short enough that she never waits for good.</summary>
        public const float Grace = 10f;

        /// <summary>Whether her AI may still give orders: a live Link session with her tools granted.
        /// Null (no Link at all): never.</summary>
        public System.Func<bool> Allowed;
        float disallowedSince = -1;
        object forPlayer;

        public Mode Current { get; private set; } = Mode.Follow;
        float comeUntil;

        /// <summary>Where she stood in the last frame she was drawn, and whether she was placed.</summary>
        public Vector3 HerPosition;
        public bool HerPlaced;

        public void Follow() => Current = Mode.Follow;

        public void Stay() => Current = Mode.Stay;

        public void Come()
        {
            Current = Mode.Come;
            comeUntil = Time.time + ComeFor;
        }

        /// <summary>She arrived, or walking up took too long: she follows as usual again.</summary>
        public void Arrived()
        {
            if (Current == Mode.Come) Current = Mode.Follow;
        }

        public bool ComeExpired => Current == Mode.Come && Time.time > comeUntil;

        public void Reset()
        {
            Current = Mode.Follow;
            disallowedSince = -1;
        }

        /// <summary>
        /// Every frame she is placed: an order is for the employee it was given with (a new game starts
        /// afresh), and lapses <see cref="Grace"/> after her AI may no longer give it (Astra closed, the
        /// session ended, her tools switched off). Without this a "stay" could keep her waiting for good.
        /// </summary>
        public void Check(object localPlayer)
        {
            if (!ReferenceEquals(localPlayer, forPlayer))
            {
                forPlayer = localPlayer;
                Reset();
                return;
            }
            if (Current == Mode.Follow)
            {
                disallowedSince = -1;
                return;
            }
            if (Allowed != null && Allowed())
            {
                disallowedSince = -1;
                return;
            }
            if (disallowedSince < 0) disallowedSince = Time.unscaledTime;
            else if (Time.unscaledTime - disallowedSince > Grace) Reset();
        }
    }
}
