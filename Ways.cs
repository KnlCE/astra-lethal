using System.Collections.Generic;
using Astra.Sdk;
using UnityEngine;
using UnityEngine.AI;

namespace AstraLethal
{
    /// <summary>
    /// Her ways across the level's mesh (<see cref="NavPath"/>), and one way round its gaps.
    /// <para>
    /// A way's two ends are on the mesh of the floor they stand on (<see cref="OnFloor"/>). The mesh's own
    /// nearest point may be a piece of it above or below that floor: inside Experimentation's facility the
    /// floor by the main entrance is a grating over a lower floor, the nearest mesh to her and to the
    /// entrance was the one under it, and she walked under the grating to the door, under you.
    /// </para>
    /// </summary>
    static class Ways
    {
        /// <summary>This near (flat), and no farther up or down than this, a way's end is where she
        /// stands, metres.</summary>
        const float EndFlat = 1.5f, EndUp = 2.5f;
        /// <summary>The mesh of a floor lies no farther up or down from it than this, metres (it lies a little
        /// over the floor, and a step's height either way).</summary>
        const float FloorUp = 0.6f;
        /// <summary>The floor under a point is looked for this far down, metres.</summary>
        const float FloorDown = 2.5f;
        /// <summary>Round a point off its floor's mesh (by a wall, at a door's threshold), the mesh of that
        /// floor is looked for on rings this far out, metres, in <see cref="Directions"/> directions.</summary>
        static readonly float[] Rings = { 0.75f, 1.5f, 2.5f };
        /// <summary>On a floor one walks on (<see cref="Wide"/>) with no mesh that near (a grating the mesh
        /// leaves out by a door), on these rings too, metres: she walks the last of it straight on the floor.</summary>
        static readonly float[] FarRings = { 3.5f, 5f, 7f };
        const int Directions = 8;
        /// <summary>A way that comes this near one of its ends (flat) and more than <see cref="UnderBy"/> under
        /// that end's floor ends under it (under a grating): not taken, metres.</summary>
        const float UnderFlat = 1f, UnderBy = 1f;

        static readonly List<Vector3> back = new List<Vector3>();
        static readonly NavMeshPath path = new NavMeshPath();
        // Spots told in the log already (a way's end under its floor), one line per spot.
        static readonly HashSet<Vector3Int> told = new HashSet<Vector3Int>();

        /// <summary>A whole way from <paramref name="from"/> to <paramref name="to"/> into
        /// <paramref name="corners"/>, its ends on the mesh of their floors; else the mesh's part that ends at
        /// <paramref name="to"/>, or the way from it back to her, walked backwards, when it ends where she
        /// stands. Never one that ends under the floor of either end.</summary>
        public static bool Find(Vector3 from, Vector3 to, List<Vector3> corners, NavPath.Options o)
        {
            float fromFloor = FloorY(from), toFloor = FloorY(to);
            if (OnFloor(from, fromFloor, out var start, out _) && OnFloor(to, toFloor, out var end, out bool endFar))
            {
                var tight = Tight(o);
                if (NavPath.Find(start, end, corners, tight) || Short(start, end, corners, tight) || Backwards(start, end, corners, tight))
                {
                    // Her floor's mesh found a step off her (by a wall, on a threshold): she walks onto it
                    // first, as the mesh's own snap has her do, not straight on to the next corner.
                    if (Flat(start - from) > 0.3f) corners.Insert(0, from);
                    // The floor's mesh stops short of the goal (a grating by a door): the last of it straight
                    // on the floor, which is clear (OnFloor).
                    if (endFar && corners.Count > 0 && Flat(corners[corners.Count - 1] - end) < 0.5f)
                    {
                        corners.Add(new Vector3(to.x, toFloor, to.z));
                        TellShort(to, toFloor, end);
                    }
                    TellNearest(to, toFloor, o.Snap);
                    return true;
                }
            }
            if ((NavPath.Find(from, to, corners, o) || Short(from, to, corners, o) || Backwards(from, to, corners, o))
                && !Under(corners, from, fromFloor, to, toFloor, tell: true))
                return true;
            corners.Clear();
            return false;
        }

        /// <summary>A whole way for measuring (who of you is nearer the goal along the mesh), as
        /// <see cref="Find"/> takes its ends, with no part of a way and nothing in the log.</summary>
        public static bool Measure(Vector3 from, Vector3 to, List<Vector3> corners, NavPath.Options o)
        {
            float fromFloor = FloorY(from), toFloor = FloorY(to);
            if (OnFloor(from, fromFloor, out var start, out _) && OnFloor(to, toFloor, out var end, out bool endFar) && NavPath.Find(start, end, corners, Tight(o)))
            {
                if (endFar) corners.Add(new Vector3(to.x, toFloor, to.z));
                return true;
            }
            if (NavPath.Find(from, to, corners, o) && !Under(corners, from, fromFloor, to, toFloor, tell: false)) return true;
            corners.Clear();
            return false;
        }

        /// <summary>The mesh of the floor at about <paramref name="floorNear"/> (a floor you stand on) nearest
        /// <paramref name="p"/>: a spot to put her that is never under it.</summary>
        public static bool OnFloorNear(Vector3 p, float floorNear, out Vector3 onMesh)
        {
            var q = new Vector3(p.x, floorNear, p.z);
            return OnFloor(q, FloorY(q), out onMesh, out _);
        }

        /// <summary>The mesh of the floor under <paramref name="p"/> (<see cref="OnFloor"/>), and that floor's
        /// height: for a log.</summary>
        public static bool AtFloor(Vector3 p, out Vector3 onMesh, out float floor)
        {
            floor = FloorY(p);
            return OnFloor(p, floor, out onMesh, out _);
        }

        static NavPath.Options Tight(NavPath.Options o)
        {
            // Both ends on the mesh already: none of it is looked for elsewhere (above, below, on rings).
            o.Snap = FloorUp;
            o.StartRings = null;
            return o;
        }

        /// <summary>The height of the floor under <paramref name="p"/> (her ground), or its own when none is
        /// within <see cref="FloorDown"/>.</summary>
        static float FloorY(Vector3 p) => Floors.Under(p, FloorDown, out var hit) ? hit.point.y : p.y;

        /// <summary>
        /// The mesh within <see cref="FloorUp"/> of the floor at <paramref name="floor"/>, nearest
        /// <paramref name="p"/> (flat): under it, else on rings round it with no wall between (on a floor one
        /// walks on, out to <see cref="FarRings"/>: <paramref name="far"/>). Never a piece of the mesh over or
        /// under that floor.
        /// </summary>
        static bool OnFloor(Vector3 p, float floor, out Vector3 onMesh, out bool far)
        {
            onMesh = p;
            far = false;
            var c = new Vector3(p.x, floor, p.z);
            for (int i = 0; i < NavMesh.GetSettingsCount(); i++)
            {
                var filter = new NavMeshQueryFilter { agentTypeID = NavMesh.GetSettingsByIndex(i).agentTypeID, areaMask = NavMesh.AllAreas };
                if (Sample(c, floor, filter, out onMesh)) return true;
                if (OnRings(p, c, floor, filter, Rings, out onMesh)) return true;
                if (Wide(p, floor) && OnRings(p, c, floor, filter, FarRings, out onMesh, alongFloor: true))
                {
                    far = true;
                    return true;
                }
            }
            onMesh = p;
            return false;
        }

        static bool OnRings(Vector3 p, Vector3 c, float floor, NavMeshQueryFilter filter, float[] rings, out Vector3 onMesh, bool alongFloor = false)
        {
            onMesh = p;
            foreach (float r in rings)
            {
                float best = float.MaxValue;
                for (int k = 0; k < Directions; k++)
                {
                    float a = k * (2f * Mathf.PI / Directions);
                    if (!Sample(c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), floor, filter, out var s)) continue;
                    if (Sight.Walls != 0 && Physics.Linecast(c + Vector3.up * 0.4f, s + Vector3.up * 0.4f, Sight.Walls, QueryTriggerInteraction.Ignore)) continue;
                    if (alongFloor && !FloorAlong(c, s, floor)) continue;
                    float d = new Vector2(s.x - p.x, s.z - p.z).sqrMagnitude;
                    if (d >= best) continue;
                    best = d;
                    onMesh = s;
                }
                if (best < float.MaxValue) return true;
            }
            return false;
        }

        /// <summary>The floor at <paramref name="floor"/> goes on under the straight line from
        /// <paramref name="a"/> to <paramref name="b"/>, every metre: no gap she would fall through.</summary>
        static bool FloorAlong(Vector3 a, Vector3 b, float floor)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt(Flat(b - a)));
            for (int k = 1; k < n; k++)
            {
                var q = Vector3.Lerp(a, b, (float)k / n);
                q.y = floor;
                if (!Floors.Under(q, FloorUp, out var hit) || Mathf.Abs(hit.point.y - floor) > FloorUp) return false;
            }
            return true;
        }

        static bool Sample(Vector3 q, float floor, NavMeshQueryFilter filter, out Vector3 s)
        {
            s = q;
            if (!NavMesh.SamplePosition(q, out var hit, FloorUp, filter)) return false;
            s = hit.position;
            return Mathf.Abs(s.y - floor) <= FloorUp;
        }

        /// <summary>The way comes near one of its ends (<see cref="UnderFlat"/>, flat) more than
        /// <see cref="UnderBy"/> under that end's floor, and not on the other end's floor, where that floor is
        /// one to walk on (<see cref="Wide"/>): it ends under it. A piece on a shelf is reached from the floor
        /// under it, as before.</summary>
        static bool Under(List<Vector3> corners, Vector3 from, float fromFloor, Vector3 to, float toFloor, bool tell)
        {
            foreach (var c in corners)
            {
                bool underGoal = Flat(c - to) <= UnderFlat && c.y < toFloor - UnderBy && Mathf.Abs(c.y - fromFloor) > UnderBy && Wide(to, toFloor);
                bool underStart = Flat(c - from) <= UnderFlat && c.y < fromFloor - UnderBy && Mathf.Abs(c.y - toFloor) > UnderBy && Wide(from, fromFloor);
                if (!underGoal && !underStart) continue;
                var at = underGoal ? to : from;
                float floor = underGoal ? toFloor : fromFloor;
                if (tell && told.Add(Vector3Int.RoundToInt(at)))
                    PluginLog.Info($"way: the mesh's way {(underGoal ? "to" : "from")} ({at.x:0.0}, {at.y:0.0}, {at.z:0.0}) runs {floor - c.y:0.0} m under its floor (y {floor:0.0}) and no mesh lies on that floor there: not taken");
                return true;
            }
            return false;
        }

        /// <summary>The floor at <paramref name="floor"/> under <paramref name="p"/> goes on a metre round it, at
        /// least three ways of four: a floor to walk on (a grating), not a shelf or a crate.</summary>
        static bool Wide(Vector3 p, float floor)
        {
            int on = 0;
            for (int k = 0; k < 4; k++)
            {
                var q = new Vector3(p.x + (k == 0 ? 1f : k == 1 ? -1f : 0f), floor, p.z + (k == 2 ? 1f : k == 3 ? -1f : 0f));
                if (Floors.Under(q, 0.3f, out var hit) && Mathf.Abs(hit.point.y - floor) <= 0.3f) on++;
            }
            return on >= 3;
        }

        /// <summary>Once per spot, for the log: the floor's mesh stops short of <paramref name="to"/>.</summary>
        static void TellShort(Vector3 to, float floor, Vector3 end)
        {
            if (!told.Add(Vector3Int.RoundToInt(to) + Vector3Int.up * 1000)) return;
            PluginLog.Info($"way: no mesh on the floor (y {floor:0.0}) at ({to.x:0.0}, {to.y:0.0}, {to.z:0.0}); its mesh ends {Flat(end - to):0.0} m off: the last of it straight on the floor");
        }

        /// <summary>Once per spot, for the log: the mesh nearest <paramref name="to"/> is not on its floor
        /// (the way was taken to the floor's mesh instead).</summary>
        static void TellNearest(Vector3 to, float floor, float snap)
        {
            if (!Floors.Under(to, FloorDown, out _)) return;
            if (!NavPath.Snap(to, Mathf.Max(0.1f, snap), out var nearest) || Mathf.Abs(nearest.y - floor) <= UnderBy) return;
            if (!told.Add(Vector3Int.RoundToInt(to))) return;
            PluginLog.Info($"way: the mesh nearest ({to.x:0.0}, {to.y:0.0}, {to.z:0.0}) is {nearest.y - floor:+0.0;-0.0} m off its floor (y {floor:0.0}): she keeps to the floor's mesh");
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        /// <summary>
        /// No whole way to <paramref name="to"/>, but the part the mesh has ends at it: its point
        /// snapped to a piece of the mesh the rest does not reach. Experimentation's main entrance: its
        /// point snaps to the ground under its platform, 2.8 m down, and the way from the ship stops on
        /// the platform 0.1 m from the door.
        /// </summary>
        static bool Short(Vector3 from, Vector3 to, List<Vector3> corners, NavPath.Options o)
        {
            corners.Clear();
            if (!Partial(from, to, o.Snap) || back.Count == 0) return false;
            var end = back[back.Count - 1];
            if (new Vector2(end.x - to.x, end.z - to.z).magnitude > EndFlat || Mathf.Abs(end.y - to.y) > EndUp) return false;
            corners.AddRange(back);
            if ((end - to).sqrMagnitude > 0.01f) corners.Add(to);
            PluginLog.Info($"way: no whole one from ({from.x:0.0}, {from.y:0.0}, {from.z:0.0}) to ({to.x:0.0}, {to.y:0.0}, {to.z:0.0}), but its part on the mesh ends {Vector3.Distance(end, to):0.0} m from it ({corners.Count} corners)");
            return true;
        }

        /// <summary>
        /// No way from <paramref name="from"/> to <paramref name="to"/>, but one the other way that ends
        /// where she stands: walked backwards. Out of Experimentation's main entrance
        /// the door's point snapped to the ground under its platform, a piece of the mesh
        /// that leads nowhere, and the way to the ship stopped 102 m short; the way from the ship came up
        /// onto the platform and stopped 0.1 m from her. She then walked out of your sight.
        /// </summary>
        static bool Backwards(Vector3 from, Vector3 to, List<Vector3> corners, NavPath.Options o)
        {
            corners.Clear();
            if (!NavPath.Find(to, from, back, o) && !Partial(to, from, o.Snap)) return false;
            if (back.Count == 0) return false;
            var end = back[back.Count - 1];
            if (new Vector2(end.x - from.x, end.z - from.z).magnitude > EndFlat || Mathf.Abs(end.y - from.y) > EndUp) return false;
            corners.Add(from);
            for (int i = back.Count - 1; i >= 0; i--) corners.Add(back[i]);
            if ((corners[corners.Count - 1] - to).sqrMagnitude > 0.01f) corners.Add(to);
            PluginLog.Info($"way: none from ({from.x:0.0}, {from.y:0.0}, {from.z:0.0}) to ({to.x:0.0}, {to.y:0.0}, {to.z:0.0}), but one the other way that ends {Vector3.Distance(end, from):0.0} m from her: she walks it backwards ({corners.Count} corners)");
            return true;
        }

        /// <summary>The mesh's way from <paramref name="a"/> toward <paramref name="b"/>, partial or whole,
        /// for any agent type the level is baked for, into <see cref="back"/>.</summary>
        static bool Partial(Vector3 a, Vector3 b, float snap)
        {
            back.Clear();
            for (int i = 0; i < NavMesh.GetSettingsCount(); i++)
            {
                var filter = new NavMeshQueryFilter { agentTypeID = NavMesh.GetSettingsByIndex(i).agentTypeID, areaMask = NavMesh.AllAreas };
                if (!NavMesh.SamplePosition(a, out var s, Mathf.Max(0.1f, snap), filter)) continue;
                if (!NavMesh.SamplePosition(b, out var e, Mathf.Max(0.1f, snap), filter)) continue;
                if (!NavMesh.CalculatePath(s.position, e.position, filter, path) || path.status == NavMeshPathStatus.PathInvalid) continue;
                back.AddRange(path.corners);
                if (back.Count > 0) return true;
            }
            return false;
        }
    }
}
