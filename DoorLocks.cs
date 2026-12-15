using System;
using System.Collections.Generic;
using System.Reflection;
using Astra.Sdk;
using UnityEngine;
using UnityEngine.AI;

namespace AstraLethal
{
    /// <summary>
    /// The facility's ordinary doors, for the foundation's door walk (<see cref="IDoorHint"/>): a closed
    /// <c>DoorLock</c> keeps its <c>NavMeshObstacle</c> on without carving, so the NavMesh's way runs through
    /// it as through an open one, and she walked through closed doors. A locked one carves (<c>LockDoor</c>),
    /// so no way runs through it; she may not open it either. She opens a door as the game's creatures do:
    /// the door's animation (<c>AnimatedObjectTrigger.TriggerAnimationNonPlayer</c>, which every player sees)
    /// and <c>OpenDoorAsEnemyServerRpc</c> (open for everyone, its obstacle off) — only when you play alone,
    /// so only on the host, after a second's stand as a creature takes.
    /// </summary>
    sealed class DoorLocks : IDoorHint
    {
        /// <summary>She stands before a door this long first, seconds (a creature's push takes about one).</summary>
        const float StandSeconds = 1f;
        /// <summary>Where she stands, out from the door's face, metres.</summary>
        const float StandOff = 0.9f;
        /// <summary>A leg passing this near a door's edge still meets it, metres.</summary>
        const float EdgeMargin = 0.3f;
        /// <summary>A door this far above or below her feet is on another floor, metres.</summary>
        const float OtherFloor = 2.5f;
        /// <summary>The doors are looked up again this often (they come with each moon's building), seconds.</summary>
        const float RefreshEvery = 5f;

        static readonly GameType DoorLock = GameType.Find("DoorLock");
        static readonly GameType AnimatedObjectTrigger = GameType.Find("AnimatedObjectTrigger");
        static readonly Member<bool> IsLocked = DoorLock.Member<bool>("isLocked");
        static readonly Member<bool> IsDoorOpened = DoorLock.Member<bool>("isDoorOpened");
        static readonly Member<object> TwinDoor = DoorLock.Member<object>("twinDoor");
        static readonly Member<bool> AnimOpen = AnimatedObjectTrigger.Member<bool>("boolValue");
        static readonly MethodInfo OpenAsEnemy = Lethal.Method(DoorLock, "OpenDoorAsEnemyServerRpc", false);
        static readonly MethodInfo TriggerNonPlayer = Lethal.Method(AnimatedObjectTrigger, "TriggerAnimationNonPlayer", false, typeof(bool), typeof(bool), typeof(bool));

        readonly List<Component> doors = new List<Component>();
        readonly HashSet<int> told = new HashSet<int>();
        float lookedAt = -100f;

        public static void Probe() => _ = IsLocked.Exists && IsDoorOpened.Exists && TwinDoor.Exists && AnimOpen.Exists
                                          && OpenAsEnemy != null && TriggerNonPlayer != null;

        public bool TryDoor(Vector3 from, Vector3 to, out DoorOnWay door)
        {
            door = default;
            Refresh();
            float best = float.MaxValue;
            Component found = null;
            Vector3 mid = default, face = default;
            float thick = 0;
            foreach (var d in doors)
            {
                if (d == null || IsDoorOpened.Get(d)) continue;
                if (!Frame(d, out var m, out var along, out float half, out var n, out float t)) continue;
                if (Mathf.Abs(m.y - from.y) > OtherFloor && Mathf.Abs(m.y - to.y) > OtherFloor) continue;
                var a = m - along * (half + EdgeMargin);
                var b = m + along * (half + EdgeMargin);
                if (!Cross(from, to, a, b, out float s) || s >= best) continue;
                best = s;
                found = d;
                mid = m;
                face = n;
                thick = t;
            }
            if (found == null) return false;
            // Her side: where she is, or (standing in the doorway) not where she goes.
            float hers = Vector3.Dot(Flat(from - mid), face);
            float side = Mathf.Abs(hers) > thick + 0.05f ? Mathf.Sign(hers) : -Mathf.Sign(Vector3.Dot(Flat(to - mid), face));
            if (side == 0) side = 1;
            var at = OnFloor(mid + face * side * (thick + StandOff), from.y);
            var through = OnFloor(mid - face * side * (thick + StandOff), to.y);
            door = new DoorOnWay { Key = found, At = at, Through = through, Name = found.gameObject.name };
            int id = found.GetInstanceID();
            if (told.Add(id))
                PluginLog.Info($"doors: '{door.Name}' at {Fmt(mid)}: {2 * Width(found):0.00} m wide, she stands at {Fmt(at)}, through at {Fmt(through)}");
            return true;
        }

        public bool CanOpen(in DoorOnWay door, out float standFor)
        {
            standFor = StandSeconds;
            var d = door.Key as Component;
            if (d == null) return false;
            if (IsLocked.Get(d)) return false;
            // Only where she acts in the world: you play alone, so this is the host, which opens doors for all.
            return LethalWorld.Alone;
        }

        public void Open(in DoorOnWay door)
        {
            if (!(door.Key is Component d) || d == null) return;
            // Asked a moment ago (CanOpen); someone may have joined since.
            if (!LethalWorld.Alone) return;
            PluginLog.Info($"doors: she opens '{door.Name}' at {Fmt(door.At)}");
            OpenOne(d);
            // A double door: both halves, as the way runs through the middle.
            if (TwinDoor.Get(d) is Component twin && twin != null && !IsDoorOpened.Get(twin) && !IsLocked.Get(twin)) OpenOne(twin);
        }

        public bool IsOpen(in DoorOnWay door)
        {
            if (!(door.Key is Component d) || d == null) return true;
            return IsDoorOpened.Get(d);
        }

        static void OpenOne(Component d)
        {
            // The animation toggles: turned only when it shows the door shut, so it never shuts an open one.
            var type = AnimatedObjectTrigger.ClrType;
            var anim = type != null ? d.GetComponent(type) : null;
            if (anim != null && !AnimOpen.Get(anim)) Lethal.Call(TriggerNonPlayer, anim, false, true, false);
            Lethal.Call(OpenAsEnemy, d);
        }

        void Refresh()
        {
            if (Time.time - lookedAt < RefreshEvery && !doors.Exists(d => d == null)) return;
            lookedAt = Time.time;
            doors.Clear();
            foreach (var o in Lethal.All(DoorLock))
                if (o is Component c && c != null) doors.Add(c);
        }

        /// <summary>
        /// The door's frame from its NavMesh obstacle (the closed panel), else its collider: its middle, the way
        /// across it with half its width, and its face (one way, flat) with half its thickness.
        /// </summary>
        static bool Frame(Component d, out Vector3 mid, out Vector3 along, out float half, out Vector3 face, out float thick)
        {
            mid = along = face = default;
            half = thick = 0;
            var t = d.transform;
            var ob = d.GetComponent<NavMeshObstacle>();
            Vector3 x, y, z;
            if (ob != null)
            {
                var size = ob.shape == NavMeshObstacleShape.Box ? ob.size : new Vector3(2 * ob.radius, ob.height, 2 * ob.radius);
                mid = t.TransformPoint(ob.center);
                x = t.TransformVector(new Vector3(size.x, 0, 0));
                y = t.TransformVector(new Vector3(0, size.y, 0));
                z = t.TransformVector(new Vector3(0, 0, size.z));
            }
            else
            {
                var c = d.GetComponent<Collider>();
                if (c == null) return false;
                var b = c.bounds;
                mid = b.center;
                x = new Vector3(b.size.x, 0, 0);
                y = new Vector3(0, b.size.y, 0);
                z = new Vector3(0, 0, b.size.z);
            }
            // The axis most upright is its height; of the other two, the longer across the floor is its width.
            Vector3 p, q;
            float ux = Upright(x), uy = Upright(y), uz = Upright(z);
            if (uy >= ux && uy >= uz) { p = x; q = z; }
            else if (ux >= uz) { p = y; q = z; }
            else { p = x; q = y; }
            p = Flat(p);
            q = Flat(q);
            if (q.sqrMagnitude > p.sqrMagnitude) (p, q) = (q, p);
            if (p.sqrMagnitude < 0.04f) return false;
            half = p.magnitude / 2;
            along = p.normalized;
            thick = q.magnitude / 2;
            face = new Vector3(-along.z, 0, along.x);
            return true;
        }

        static float Width(Component d) => Frame(d, out _, out _, out float half, out _, out _) ? half : 0;

        static float Upright(Vector3 v) => v.sqrMagnitude < 1e-6f ? 0 : Mathf.Abs(v.y) / v.magnitude;

        /// <summary>Where the leg from <paramref name="p"/> to <paramref name="q"/> crosses the line from
        /// <paramref name="a"/> to <paramref name="b"/> across the floor: <paramref name="s"/> of the way along the leg.</summary>
        static bool Cross(Vector3 p, Vector3 q, Vector3 a, Vector3 b, out float s)
        {
            s = 0;
            float rx = q.x - p.x, rz = q.z - p.z, ex = b.x - a.x, ez = b.z - a.z;
            float den = rx * ez - rz * ex;
            if (Mathf.Abs(den) < 1e-6f) return false;
            float wx = a.x - p.x, wz = a.z - p.z;
            s = (wx * ez - wz * ex) / den;
            float u = (wx * rz - wz * rx) / den;
            return s >= 0 && s <= 1 && u >= 0 && u <= 1;
        }

        /// <summary><paramref name="p"/> on the NavMesh's floor near it, else at <paramref name="y"/>.</summary>
        static Vector3 OnFloor(Vector3 p, float y)
        {
            p.y = y;
            return NavPath.Floor(p, 1.5f, out var floor) ? floor : p;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

        static string Fmt(Vector3 v) => $"({v.x:0.0}, {v.y:0.0}, {v.z:0.0})";
    }
}
