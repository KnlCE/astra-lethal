using System.Collections.Generic;
using Astra.Sdk;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// The way up into the ship and back down. The ship is not on the moon's mesh (it lands on the moon
    /// and leaves it): the mesh lies on the ground under it. In the live check of 2026-12-12 the ship's
    /// spot landed on the mesh 2.1 m below its floor, and she paced the ground under the ship while you
    /// stood in it. Its open side is found by looking out of its room: she walks the mesh to the ground
    /// outside that side, then straight in across the floor (and the other way out).
    /// </summary>
    static class Boarding
    {
        const int Directions = 24;
        /// <summary>How far past the room's edge the ground outside its open side is, metres.</summary>
        const float OutsideBy = 2.5f;
        /// <summary>How far inside the room's edge the step in is, metres.</summary>
        const float InsideBy = 1f;

        /// <summary>Why the last <see cref="Plan"/> or <see cref="Door"/> found no way (for a log).</summary>
        public static string Why { get; private set; } = "";

        static readonly NavPath.Options Way = WayOptions();

        static NavPath.Options WayOptions()
        {
            var o = NavPath.Options.Default;
            o.Snap = 3f;
            return o;
        }

        /// <summary>
        /// A way from <paramref name="from"/> to <paramref name="to"/> where one end, or both, is in the
        /// ship's room, into <paramref name="corners"/>; false when neither is (the caller asks the mesh
        /// itself) or when there is no way in (the room, its open side or the mesh outside not found).
        /// <paramref name="handled"/>: one end was in the room, so the answer is this one's.
        /// </summary>
        public static bool Plan(Vector3 from, Vector3 to, List<Vector3> corners, out bool handled)
        {
            bool fromIn = Haul.InShipRoom(from), toIn = Haul.InShipRoom(to);
            handled = fromIn || toIn;
            corners.Clear();
            if (!handled) return false;
            if (fromIn && toIn)
            {
                // Across the room: it is open, and its floor is not on the mesh.
                corners.Add(from);
                corners.Add(to);
                return true;
            }
            if (!Door(out var outside, out var inside)) return false;
            if (toIn)
            {
                if (!NavPath.Find(from, outside, corners, Way)) return No($"no mesh way to the ground outside its open side {F(outside)}: {NavPath.Explain(from, outside, Way)}");
                corners.Add(inside);
                corners.Add(to);
                return true;
            }
            var rest = new List<Vector3>();
            if (!NavPath.Find(outside, to, rest, Way)) return No($"no mesh way from the ground outside its open side {F(outside)}: {NavPath.Explain(outside, to, Way)}");
            corners.Add(from);
            corners.Add(inside);
            corners.AddRange(rest);
            return true;
        }

        /// <summary>
        /// The ground outside the ship's open side (on the mesh) and a spot a step inside it; false
        /// without the room, or with every side shut (the hangar door closed).
        /// </summary>
        public static bool Door(out Vector3 outside, out Vector3 inside)
        {
            outside = inside = default;
            var room = LethalWorld.ShipRoom;
            if (room == null) return No("no ship room");
            var b = room.bounds;
            int mask = Sight.Walls;
            if (mask == 0) return No("no wall mask yet");
            var top = new Vector3(b.center.x, b.max.y, b.center.z);
            if (!Physics.Raycast(top, Vector3.down, out var floor, b.size.y + 1f, mask, QueryTriggerInteraction.Ignore)) return No($"no floor under the room's top {F(top)}");
            var eye = floor.point + Vector3.up;
            float reach = Mathf.Max(b.extents.x, b.extents.z) * 2f + OutsideBy;
            var open = Vector3.zero;
            int count = 0;
            for (int i = 0; i < Directions; i++)
            {
                float a = i * (2f * Mathf.PI / Directions);
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                if (Physics.Raycast(eye, dir, reach, mask, QueryTriggerInteraction.Ignore)) continue;
                open += dir;
                count++;
            }
            if (count == 0 || open.sqrMagnitude < 1e-4f) return No($"every side shut: all {Directions} rays from {F(eye)} hit within {reach:0.0} m");
            var side = open.normalized;
            float edge = Edge(b, eye, side);
            var outPoint = eye + side * (edge + OutsideBy);
            if (!NavPath.Snap(outPoint, 4f, out outside)) return No($"the ground outside its open side {F(outPoint)} ({count} of {Directions} rays out) is not on the mesh within 4 m");
            var inPoint = eye + side * Mathf.Max(0f, edge - InsideBy);
            inside = Physics.Raycast(inPoint, Vector3.down, out var at, 2f, mask, QueryTriggerInteraction.Ignore) ? at.point : floor.point;
            return true;
        }

        static bool No(string why)
        {
            Why = why;
            return false;
        }

        static string F(Vector3 p) => $"({p.x:0.0}, {p.y:0.0}, {p.z:0.0})";

        /// <summary>How far from <paramref name="p"/> (inside <paramref name="b"/>) along the flat
        /// <paramref name="dir"/> the box's side is, metres.</summary>
        static float Edge(Bounds b, Vector3 p, Vector3 dir)
        {
            float t = float.MaxValue;
            if (Mathf.Abs(dir.x) > 1e-4f) t = Mathf.Min(t, ((dir.x > 0 ? b.max.x : b.min.x) - p.x) / dir.x);
            if (Mathf.Abs(dir.z) > 1e-4f) t = Mathf.Min(t, ((dir.z > 0 ? b.max.z : b.min.z) - p.z) / dir.z);
            return t == float.MaxValue ? 0f : Mathf.Max(0f, t);
        }
    }
}
