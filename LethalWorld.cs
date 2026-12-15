using Astra.Sdk;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// The round as the game keeps it: where the ship is, the moon's clock, the quota, the crew's
    /// credits, and whether you play alone. Read-only, by name (<see cref="Lethal"/>).
    /// </summary>
    static class LethalWorld
    {
        // StartOfRound
        static readonly Member<bool> InShipPhase = Lethal.StartOfRound.Member<bool>("inShipPhase");
        static readonly Member<bool> ShipHasLanded = Lethal.StartOfRound.Member<bool>("shipHasLanded");
        static readonly Member<bool> ShipIsLeaving = Lethal.StartOfRound.Member<bool>("shipIsLeaving");
        static readonly Member<bool> TravellingToNewLevel = Lethal.StartOfRound.Member<bool>("travellingToNewLevel");
        static readonly Member<bool> HangarDoorsClosed = Lethal.StartOfRound.Member<bool>("hangarDoorsClosed");
        static readonly Member<int> ConnectedPlayersAmount = Lethal.StartOfRound.Member<int>("connectedPlayersAmount");
        static readonly Member<object> CurrentLevel = Lethal.StartOfRound.Member<object>("currentLevel");
        static readonly Member<float> CompanyBuyingRate = Lethal.StartOfRound.Member<float>("companyBuyingRate");
        static readonly Member<Transform> ElevatorTransform = Lethal.StartOfRound.Member<Transform>("elevatorTransform");
        static readonly Member<Collider> ShipInnerRoomBounds = Lethal.StartOfRound.Member<Collider>("shipInnerRoomBounds");
        static readonly Member<Collider> ShipBounds = Lethal.StartOfRound.Member<Collider>("shipBounds");

        // SelectableLevel
        static readonly Member<string> PlanetName = Lethal.SelectableLevel.Member<string>("PlanetName");
        static readonly Member<string> SceneName = Lethal.SelectableLevel.Member<string>("sceneName");
        static readonly Member<bool> PlanetHasTime = Lethal.SelectableLevel.Member<bool>("planetHasTime");
        static readonly Member<object> CurrentWeather = Lethal.SelectableLevel.Member<object>("currentWeather");
        static readonly Member<float> DaySpeedMultiplier = Lethal.SelectableLevel.Member<float>("DaySpeedMultiplier");

        // TimeOfDay
        static readonly Member<float> CurrentDayTime = Lethal.TimeOfDay.Member<float>("currentDayTime");
        static readonly Member<float> TotalTime = Lethal.TimeOfDay.Member<float>("totalTime");
        static readonly Member<float> LengthOfHours = Lethal.TimeOfDay.Member<float>("lengthOfHours");
        static readonly Member<int> NumberOfHours = Lethal.TimeOfDay.Member<int>("numberOfHours");
        static readonly Member<float> GlobalTimeSpeedMultiplier = Lethal.TimeOfDay.Member<float>("globalTimeSpeedMultiplier");
        static readonly Member<float> ShipLeaveAutomaticallyTime = Lethal.TimeOfDay.Member<float>("shipLeaveAutomaticallyTime");
        static readonly Member<int> ProfitQuota = Lethal.TimeOfDay.Member<int>("profitQuota");
        static readonly Member<int> QuotaFulfilled = Lethal.TimeOfDay.Member<int>("quotaFulfilled");
        static readonly Member<int> DaysUntilDeadline = Lethal.TimeOfDay.Member<int>("daysUntilDeadline");

        // GameNetworkManager
        static readonly Member<bool> IsHostingGame = Lethal.GameNetworkManager.Member<bool>("isHostingGame");

        // Terminal
        static readonly Member<int> GroupCredits = Lethal.Terminal.Member<int>("groupCredits");

        /// <summary>Where the ship is in its day.</summary>
        public enum Phase { Out, Orbit, Landing, Landed, Leaving }

        /// <summary>A round exists: you are in a game (the ship), not in the main menu.</summary>
        public static bool InGame => Lethal.Round != null && LethalPlayer.Local != null;

        public static Phase Now
        {
            get
            {
                var r = Lethal.Round;
                if (r == null || LethalPlayer.Local == null) return Phase.Out;
                if (ShipIsLeaving.Get(r)) return Phase.Leaving;
                if (InShipPhase.Get(r) || TravellingToNewLevel.Get(r)) return Phase.Orbit;
                return ShipHasLanded.Get(r) ? Phase.Landed : Phase.Landing;
            }
        }

        /// <summary>The wire word of <see cref="Now"/> (the context's and get_status's <c>phase</c>).</summary>
        public static string PhaseWord
        {
            get
            {
                switch (Now)
                {
                    case Phase.Orbit: return "orbit";
                    case Phase.Landing: return "landing";
                    case Phase.Landed: return AtCompany ? "company" : "landed";
                    case Phase.Leaving: return "leaving";
                    default: return "out";
                }
            }
        }

        /// <summary>
        /// You play alone: you host the game and nobody else is connected (the game counts the others in
        /// <c>connectedPlayersAmount</c>). Anything unknown is NOT alone: her world actions are refused.
        /// </summary>
        public static bool Alone
        {
            get
            {
                var net = Lethal.Network;
                var r = Lethal.Round;
                if (net == null || r == null) return false;
                if (!IsHostingGame.Get(net)) return false;
                if (!ConnectedPlayersAmount.Exists) return false;
                return ConnectedPlayersAmount.Get(r, 99) == 0;
            }
        }

        static object Level => Lethal.Round is object r ? CurrentLevel.Get(r) : null;

        /// <summary>The Company building's moon (where scrap is sold).</summary>
        public static bool AtCompany => Level is object l && SceneName.Get(l) == "CompanyBuilding";

        /// <summary>The moon, as a word of the schemas' enum (data: matched by its name's words).</summary>
        public static string Moon
        {
            get
            {
                var l = Level;
                if (l == null) return "unknown";
                if (SceneName.Get(l) == "CompanyBuilding") return "gordion";
                string n = (PlanetName.Get(l) ?? "").ToLowerInvariant();
                foreach (var m in Moons)
                    if (n.Contains(m)) return m;
                return "other";
            }
        }

        /// <summary>The vanilla moons, by the word in their name.</summary>
        public static readonly string[] Moons =
        {
            "experimentation", "assurance", "vow", "gordion", "march", "adamance", "rend", "dine",
            "offense", "titan", "artifice", "embrion", "liquidation",
        };

        /// <summary>The moon's weather today (<c>LevelWeatherType</c>).</summary>
        public static string Weather
        {
            get
            {
                var l = Level;
                if (l == null) return "unknown";
                switch (Lethal.Int(CurrentWeather, l, -2))
                {
                    case -1: return "clear";
                    case 0: return "dust";
                    case 1: return "rain";
                    case 2: return "storm";
                    case 3: return "fog";
                    case 4: return "flood";
                    case 5: return "eclipse";
                    case -2: return "unknown";
                    default: return "other";
                }
            }
        }

        /// <summary>
        /// The moon's clock as the HUD shows it: hours since midnight (6.0 = 6 AM when you land).
        /// NaN with no moon clock (orbit, the Company).
        /// </summary>
        public static float ClockHours
        {
            get
            {
                var t = Lethal.Time;
                if (t == null || !HasClock) return float.NaN;
                float total = TotalTime.Get(t);
                if (total <= 0) return float.NaN;
                float n = Mathf.Clamp01(CurrentDayTime.Get(t) / total);
                return 6f + n * NumberOfHours.Get(t);
            }
        }

        static bool HasClock
        {
            get
            {
                var l = Level;
                var p = Now;
                return l != null && PlanetHasTime.Get(l, true) && (p == Phase.Landed || p == Phase.Landing);
            }
        }

        /// <summary>
        /// The moon's hours until the ship leaves on its own at midnight, and the real minutes that is.
        /// NaN with no moon clock. The game moves its clock <c>globalTimeSpeedMultiplier</c> ×
        /// <c>DaySpeedMultiplier</c> game seconds per real second (TimeOfDay.MoveTimeOfDay).
        /// </summary>
        public static void UntilLeaving(out float gameHours, out float realMinutes)
        {
            gameHours = realMinutes = float.NaN;
            var t = Lethal.Time;
            var l = Level;
            if (t == null || l == null || !HasClock) return;
            float total = TotalTime.Get(t), hour = LengthOfHours.Get(t);
            if (total <= 0 || hour <= 0) return;
            float leaveAt = ShipLeaveAutomaticallyTime.Get(t, 0.996f) * total;
            float left = Mathf.Max(0, leaveAt - CurrentDayTime.Get(t));
            gameHours = left / hour;
            float speed = GlobalTimeSpeedMultiplier.Get(t, 1f) * DaySpeedMultiplier.Get(l, 1f);
            if (speed > 0) realMinutes = left / speed / 60f;
        }

        public static int ProfitQuotaNow => Lethal.Time is object t ? ProfitQuota.Get(t) : 0;
        public static int QuotaFulfilledNow => Lethal.Time is object t ? QuotaFulfilled.Get(t) : 0;
        public static int DaysLeft => Lethal.Time is object t ? DaysUntilDeadline.Get(t) : 0;

        /// <summary>What is still to sell for this quota (0 once met).</summary>
        public static int QuotaLeft => Mathf.Max(0, ProfitQuotaNow - QuotaFulfilledNow);

        /// <summary>What the Company pays today for each credit of scrap value (1 = full price).</summary>
        public static float BuyingRate => Lethal.Round is object r ? CompanyBuyingRate.Get(r, 1f) : 1f;

        /// <summary>The crew's credits on the terminal (-1 when unknown).</summary>
        public static int Credits
        {
            get
            {
                var term = Lethal.First(Lethal.Terminal);
                return term != null && GroupCredits.Exists ? GroupCredits.Get(term, -1) : -1;
            }
        }

        public static bool HangarClosed => Lethal.Round is object r && HangarDoorsClosed.Get(r, true);

        /// <summary>The ship's moving floor (what carries the loot in it), or null.</summary>
        public static Transform ShipFloor => Lethal.Round is object r ? ElevatorTransform.Get(r) : null;

        /// <summary>The whole ship (its room and the ramp), or null.</summary>
        public static Collider ShipHull => Lethal.Round is object r ? ShipBounds.Get(r) : null;

        /// <summary>The ship's room (the bounds where an item counts as in the ship), or null.</summary>
        public static Collider ShipRoom => Lethal.Round is object r ? ShipInnerRoomBounds.Get(r) : null;

        public static void Probe()
        {
            var r = Lethal.Round;
            _ = Now;
            _ = Moon;
            _ = Weather;
            _ = Alone;
            UntilLeaving(out _, out _);
            _ = QuotaLeft;
            _ = BuyingRate;
            if (r != null) _ = HangarClosed;
        }
    }
}
