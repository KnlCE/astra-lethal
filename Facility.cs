using System.Reflection;
using Astra.Sdk;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// The facility's secure doors, turrets, landmines and spike traps, worked the way a crewmate at the
    /// ship's terminal works them: each is a <c>TerminalAccessibleObject</c> with a code on the radar,
    /// and typing the code calls <c>CallFunctionFromTerminal</c> — a secure door opens or closes, a
    /// turret, mine or trap is switched off for a few seconds (the game's own cooldown says how long and
    /// when the code works again).
    /// </summary>
    static class Facility
    {
        /// <summary>"Near you", metres.</summary>
        public const float NearReach = 25f;

        static readonly Member<bool> IsBigDoor = Lethal.TerminalAccessibleObject.Member<bool>("isBigDoor");
        static readonly Member<bool> IsDoorOpen = Lethal.TerminalAccessibleObject.Member<bool>("isDoorOpen");
        static readonly Member<bool> IsPoweredOn = Lethal.TerminalAccessibleObject.Member<bool>("isPoweredOn");
        static readonly Member<bool> InCooldown = Lethal.TerminalAccessibleObject.Member<bool>("inCooldown");
        static readonly MethodInfo CallFunctionFromTerminal = Lethal.Method(Lethal.TerminalAccessibleObject, "CallFunctionFromTerminal", false);

        public enum Kind { Door, Turret, Mine, Trap, Other }

        static Kind KindOf(Component o)
        {
            if (IsBigDoor.Get(o)) return Kind.Door;
            if (Has(o, Lethal.Turret)) return Kind.Turret;
            if (Has(o, Lethal.Landmine)) return Kind.Mine;
            if (Has(o, Lethal.SpikeRoofTrap)) return Kind.Trap;
            return Kind.Other;
        }

        static bool Has(Component o, GameType t)
        {
            var type = t.ClrType;
            if (type == null) return false;
            return o.GetComponent(type) != null || o.GetComponentInParent(type) != null || o.GetComponentInChildren(type) != null;
        }

        /// <summary>What an action did.</summary>
        public struct Outcome
        {
            /// <summary>Objects of the asked kind in range.</summary>
            public int Found;
            /// <summary>Worked now.</summary>
            public int Done;
            /// <summary>Already as asked (a door), or cooling down from the last code, or without power.</summary>
            public int Skipped;
        }

        /// <summary>
        /// <paramref name="action"/>: <c>open_doors</c>, <c>close_doors</c>, <c>disable_turrets</c>,
        /// <c>disable_mines</c>, <c>disable_traps</c>, <c>disable_all</c> (turrets, mines and traps);
        /// within <see cref="NearReach"/> of <paramref name="you"/>, or on the whole moon
        /// (<paramref name="all"/>). Null for an action that is not one of these.
        /// </summary>
        public static Outcome? Act(string action, bool all, Vector3 you)
        {
            bool? open = action == "open_doors" ? true : action == "close_doors" ? (bool?)false : null;
            bool Wanted(Kind k)
            {
                switch (action)
                {
                    case "open_doors": case "close_doors": return k == Kind.Door;
                    case "disable_turrets": return k == Kind.Turret;
                    case "disable_mines": return k == Kind.Mine;
                    case "disable_traps": return k == Kind.Trap;
                    default: return k == Kind.Turret || k == Kind.Mine || k == Kind.Trap; // disable_all
                }
            }
            switch (action)
            {
                case "open_doors": case "close_doors": case "disable_turrets": case "disable_mines": case "disable_traps": case "disable_all":
                    break;
                default:
                    return null;
            }
            var outcome = new Outcome();
            foreach (var x in Lethal.All(Lethal.TerminalAccessibleObject))
            {
                var o = x as Component;
                if (o == null || !o.gameObject.activeInHierarchy) continue;
                if (!all && (o.transform.position - you).sqrMagnitude > NearReach * NearReach) continue;
                var kind = KindOf(o);
                if (!Wanted(kind)) continue;
                outcome.Found++;
                if (InCooldown.Get(o) || !IsPoweredOn.Get(o, true) || (kind == Kind.Door && open.HasValue && IsDoorOpen.Get(o) == open.Value))
                {
                    outcome.Skipped++;
                    continue;
                }
                if (Lethal.Call(CallFunctionFromTerminal, o)) outcome.Done++;
                else outcome.Skipped++;
            }
            return outcome;
        }

        public static void Probe()
        {
            _ = IsBigDoor.Exists && IsDoorOpen.Exists && IsPoweredOn.Exists && InCooldown.Exists;
        }
    }
}
