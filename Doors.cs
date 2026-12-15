using System.Collections.Generic;
using Astra.Sdk;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// The facility's doors: the facility is a building far under the moon's ground, and every
    /// <c>EntranceTeleport</c> (the main entrance, the fire exits) is a pair, one outside and one inside,
    /// with the same <c>entranceId</c> (<c>EntranceTeleport.FindExitPoint</c>). Its <c>entrancePoint</c> is
    /// the spot in front of it where a player comes out: she walks to this side's spot and comes out at
    /// the other side's, as a player does through the door.
    /// </summary>
    static class Doors
    {
        static readonly GameType EntranceTeleport = GameType.Find("EntranceTeleport");
        static readonly Member<bool> IsEntranceToBuilding = EntranceTeleport.Member<bool>("isEntranceToBuilding");
        static readonly Member<Transform> EntrancePoint = EntranceTeleport.Member<Transform>("entrancePoint");
        static readonly Member<int> EntranceId = EntranceTeleport.Member<int>("entranceId");

        public struct Way
        {
            /// <summary>The spot in front of the door on this side.</summary>
            public Vector3 Door;
            /// <summary>Where she comes out on the other side.</summary>
            public Vector3 Beyond;
        }

        public static void Probe() => _ = IsEntranceToBuilding.Exists && EntrancePoint.Exists && EntranceId.Exists;

        /// <summary>
        /// The door from <paramref name="from"/> on this side (<paramref name="inside"/> the facility or out
        /// on the moon) that makes the shortest way to <paramref name="goal"/> on the other side, by straight
        /// lines: a fire exit may come out far from the ship.
        /// </summary>
        public static bool Best(Vector3 from, bool inside, Vector3 goal, out Way way)
        {
            way = default;
            var all = Lethal.All(EntranceTeleport);
            float best = float.MaxValue;
            foreach (var a in all)
            {
                if (!(a is Component door) || door == null) continue;
                // Inside, the doors are the facility's own (not entrances TO the building).
                if (IsEntranceToBuilding.Get(door) == inside) continue;
                var here = EntrancePoint.Get(door);
                if (here == null) continue;
                var there = Pair(all, door);
                if (there == null) continue;
                float d = Vector3.Distance(from, here.position) + Vector3.Distance(there.position, goal);
                if (d >= best) continue;
                best = d;
                way = new Way { Door = here.position, Beyond = there.position };
            }
            return best < float.MaxValue;
        }

        /// <summary>Which side of the facility's doors <paramref name="p"/> is on: the side of the door
        /// point nearest it (the facility lies far from the moon's surface). Null without doors.</summary>
        public static bool? Inside(Vector3 p)
        {
            bool? side = null;
            float best = float.MaxValue;
            foreach (var a in Lethal.All(EntranceTeleport))
            {
                if (!(a is Component door) || door == null) continue;
                var at = EntrancePoint.Get(door);
                if (at == null) continue;
                float d = (at.position - p).sqrMagnitude;
                if (d >= best) continue;
                best = d;
                side = !IsEntranceToBuilding.Get(door);
            }
            return side;
        }

        /// <summary>Every door point and its side (true: inside the facility), for a log.</summary>
        public static List<(Vector3 at, bool inside)> Points()
        {
            var points = new List<(Vector3, bool)>();
            foreach (var a in Lethal.All(EntranceTeleport))
                if (a is Component door && door != null && EntrancePoint.Get(door) is Transform t && t != null)
                    points.Add((t.position, !IsEntranceToBuilding.Get(door)));
            return points;
        }

        /// <summary>Every door on this side (<paramref name="inside"/> the facility or out on the moon): its
        /// spot here, where it comes out, and its id (0: the main entrance, else a fire exit).</summary>
        public static List<(Way way, int id)> Each(bool inside)
        {
            var doors = new List<(Way, int)>();
            var all = Lethal.All(EntranceTeleport);
            foreach (var a in all)
            {
                if (!(a is Component door) || door == null || IsEntranceToBuilding.Get(door) == inside) continue;
                var here = EntrancePoint.Get(door);
                var there = here != null ? Pair(all, door) : null;
                if (there == null) continue;
                doors.Add((new Way { Door = here.position, Beyond = there.position }, EntranceId.Get(door, -1)));
            }
            return doors;
        }

        /// <summary>The door points out on the moon and their ids (0: the main entrance, else a fire exit), for a log.</summary>
        public static List<(Vector3 at, int id)> OutsideDoors()
        {
            var doors = new List<(Vector3, int)>();
            foreach (var a in Lethal.All(EntranceTeleport))
                if (a is Component door && door != null && IsEntranceToBuilding.Get(door) && EntrancePoint.Get(door) is Transform t && t != null)
                    doors.Add((t.position, EntranceId.Get(door, -1)));
            return doors;
        }

        static Transform Pair(Object[] all, Component door)
        {
            bool side = IsEntranceToBuilding.Get(door);
            int id = EntranceId.Get(door, -1);
            foreach (var o in all)
            {
                if (!(o is Component other) || other == null || other == door) continue;
                if (IsEntranceToBuilding.Get(other) != side && EntranceId.Get(other, -2) == id) return EntrancePoint.Get(other);
            }
            return null;
        }
    }
}
