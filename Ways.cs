using System.Collections.Generic;
using Astra.Sdk;
using UnityEngine;
using UnityEngine.AI;

namespace AstraLethal
{
    /// <summary>Her ways across the level's mesh (<see cref="NavPath"/>), and one way round its gaps.</summary>
    static class Ways
    {
        /// <summary>This near (flat), and no farther up or down than this, a way's end is where she
        /// stands, metres.</summary>
        const float EndFlat = 1.5f, EndUp = 2.5f;

        static readonly List<Vector3> back = new List<Vector3>();
        static readonly NavMeshPath path = new NavMeshPath();

        /// <summary>A whole way from <paramref name="from"/> to <paramref name="to"/> into
        /// <paramref name="corners"/>; else the way from <paramref name="to"/> back to her, walked
        /// backwards, when it ends where she stands.</summary>
        public static bool Find(Vector3 from, Vector3 to, List<Vector3> corners, NavPath.Options o)
            => NavPath.Find(from, to, corners, o) || Short(from, to, corners, o) || Backwards(from, to, corners, o);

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
        /// where she stands: walked backwards. Out of Experimentation's main entrance (live check
        /// 2026-12-13) the door's point snapped to the ground under its platform, a piece of the mesh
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
