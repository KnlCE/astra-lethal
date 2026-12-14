// Copy of astra-repo 147d8d4 (Shared/Navigation.cs): NavPath is the SDK's now, her walk the SDK's Gait. Edit it there, not here.
// SPDX-License-Identifier: MIT
// Shared with other game integrations, a candidate for the Astra SDK. astra-repo is its only author:
// others copy it and send changes here. No game types here,
// only UnityEngine and the Astra SDK, and every limit is a parameter.
using System.Collections.Generic;
using Astra.Sdk;
using UnityEngine;
using UnityEngine.AI;

namespace Astra.Repo.Shared
{
    // NavPath moved into the Astra SDK (Astra.Sdk.NavPath, foundation path hint, astra-bepinex #20).

    /// <summary>
    /// Walks one point (a companion's feet, or anything that should follow a path at a pace) along a path of
    /// corners from <see cref="NavPath.Find"/>. Holds where it is on the path between frames.
    /// </summary>
    public sealed class Walker
    {
        readonly List<Vector3> path = new List<Vector3>();
        int corner;

        /// <summary>A corner on the way is passed within this, metres: her gait turns in an arc and
        /// need not touch it.</summary>
        public const float PassWithin = 0.4f;

        // Her gait (the SDK's Gait: a person's speed-up, stop and turn), one for her whatever she walks
        // for: walking back to you after a job carries on the step she was in, not from standing. After a
        // frame no walker stepped her (she stood, was placed at the cart's handle), she sets off from
        // standing again.
        static Gait gait;
        static int steppedAt = -10;

        /// <summary>The corners being walked (read-only use).</summary>
        public IReadOnlyList<Vector3> Path => path;

        public bool HasPath => path.Count > 0;

        /// <summary>The last corner was reached.</summary>
        public bool Done => corner >= path.Count;

        public Vector3 End => path.Count > 0 ? path[path.Count - 1] : Vector3.zero;

        public void Set(List<Vector3> corners)
        {
            path.Clear();
            path.AddRange(corners);
            corner = path.Count > 1 ? 1 : path.Count;
        }

        public void Clear()
        {
            path.Clear();
            corner = 0;
        }

        /// <summary>What is left of the path from <paramref name="at"/>, metres.</summary>
        public float Remaining(Vector3 at)
        {
            if (Done) return 0;
            float l = Flat(path[corner] - at);
            for (int i = corner + 1; i < path.Count; i++) l += Vector3.Distance(path[i - 1], path[i]);
            return l;
        }

        /// <summary>
        /// <paramref name="from"/> moved <paramref name="distance"/> metres along the path (corners passed on
        /// the way are spent), its height following the path; <paramref name="dir"/> is the way it went.
        /// </summary>
        public Vector3 Advance(Vector3 from, float distance, out Vector3 dir)
        {
            var p = from;
            dir = Vector3.zero;
            float left = distance;
            while (left > 0 && corner < path.Count)
            {
                var c = path[corner];
                var flat = new Vector3(c.x - p.x, 0, c.z - p.z);
                float d = flat.magnitude;
                if (d <= left)
                {
                    p = c;
                    left -= d;
                    corner++;
                    if (d > 0.001f) dir = flat / d;
                }
                else
                {
                    dir = flat / d;
                    p += dir * left;
                    p.y = Mathf.Lerp(p.y, c.y, left / d);
                    left = 0;
                }
            }
            return p;
        }

        /// <summary>
        /// For something the path does not move itself (a body pushed by forces): the corners
        /// <paramref name="at"/> came within <paramref name="reach"/> metres of are spent, and the next one
        /// is where to head (the end once all are spent).
        /// </summary>
        public Vector3 Aim(Vector3 at, float reach)
        {
            while (corner < path.Count - 1 && Flat(path[corner] - at) < reach) corner++;
            if (corner == path.Count - 1 && Flat(path[corner] - at) < reach) corner = path.Count;
            return path.Count == 0 ? at : path[Mathf.Min(corner, path.Count - 1)];
        }

        /// <summary>The point <paramref name="ahead"/> metres along the path from <paramref name="at"/>,
        /// without spending any corner (where to aim something that follows the walker).</summary>
        public Vector3 Peek(Vector3 at, float ahead)
        {
            int saved = corner;
            var p = Advance(at, ahead, out _);
            corner = saved;
            return p;
        }

        /// <summary>
        /// One frame of the companion walking the path at <paramref name="pace"/> metres a second, by her
        /// gait (<see cref="Gait"/>: she picks up speed, slows into a sharp turn and into a stop at the
        /// path's end, never a constant speed from her first step): her feet on the ground below the path
        /// (<see cref="FrameContext.GroundBelow"/>), turned her way at <paramref name="turnRate"/> radians a
        /// second. True once she is at its end.
        /// </summary>
        public bool Step(FrameContext f, float pace, float turnRate = 6f)
        {
            var her = f.Her;
            var at = her.Position;
            Continue(her);
            while (corner < path.Count - 1 && Passed(at, corner)) corner++;
            if (Done)
            {
                gait.Stop();
                return true;
            }
            var c = path[corner];
            bool last = corner == path.Count - 1;
            float d = Flat(c - at);
            if (!last) pace = Mathf.Min(pace, CornerPace(d, at, c, path[corner + 1]));
            var step = gait.Walk(at, c, pace, f.DeltaTime, stopThere: last);
            var p = at + step;
            if (d > 1e-3f) p.y = Mathf.Lerp(at.y, c.y, Mathf.Clamp01(step.magnitude / d));
            if (last && Flat(c - p) <= Gait.ArrivedWithin && gait.Speed < 0.2f) corner = path.Count;
            Place(f, p, gait.Speed > 0.05f ? gait.Direction : new Vector3(c.x - p.x, 0, c.z - p.z), turnRate);
            return Done;
        }

        /// <summary>
        /// One frame of the companion walking straight to <paramref name="to"/> (near, nothing between) at
        /// <paramref name="pace"/> by her gait, slowing into a stop there. True once she stands there.
        /// </summary>
        public static bool StepTo(FrameContext f, Vector3 to, float pace, float turnRate = 6f)
        {
            var her = f.Her;
            var at = her.Position;
            Continue(her);
            var p = at + gait.Walk(at, to, pace, f.DeltaTime, stopThere: true);
            Place(f, p, gait.Speed > 0.05f ? gait.Direction : Vector3.zero, turnRate);
            return Flat(to - p) <= Gait.ArrivedWithin && gait.Speed < 0.2f;
        }

        /// <summary>The speed she takes a corner at: <see cref="CornerTop"/> straight on, down to
        /// <see cref="CornerLeast"/> for a turn back (about a walk for a right angle).</summary>
        const float CornerTop = 3f, CornerLeast = 0.5f;

        /// <summary>
        /// The fastest she walks <paramref name="left"/> metres before the corner <paramref name="c"/> (from
        /// <paramref name="at"/>, on to <paramref name="next"/>), so that slowing as her gait does she takes
        /// its turn at a corner's speed: √(A² + c²), A her gait's <see cref="Gait.ArriveSpeed"/>. At speed her
        /// gait turns in an arc v²/4 wide and Place minds no collider, so at full pace a right angle swung her
        /// a metre off the path, into a door's jamb or over the top of a stair. The same cap as the
        /// foundation's follower (its PathLaw.CornerCap, internal to the SDK).
        /// </summary>
        static float CornerPace(float left, Vector3 at, Vector3 c, Vector3 next)
        {
            float a = gait.ArriveSpeed(left);
            float inX = c.x - at.x, inZ = c.z - at.z, outX = next.x - c.x, outZ = next.z - c.z;
            float inLen = Mathf.Sqrt(inX * inX + inZ * inZ), outLen = Mathf.Sqrt(outX * outX + outZ * outZ);
            float cos = inLen > 1e-3f && outLen > 1e-3f ? (inX * outX + inZ * outZ) / (inLen * outLen) : 1f;
            float k = (1 + Mathf.Clamp(cos, -1f, 1f)) * 0.5f;
            float turn = CornerLeast + (CornerTop - CornerLeast) * k * k;
            return Mathf.Sqrt(a * a + turn * turn);
        }

        static void Continue(Her her)
        {
            int frame = Time.frameCount;
            if (frame != steppedAt && frame != steppedAt + 1) gait = Gait.Standing(her.Facing);
            steppedAt = frame;
        }

        /// <summary>Corner <paramref name="i"/> is behind her: within <see cref="PassWithin"/>, or gone past
        /// along the leg into it (within a metre: her arc swung round it).</summary>
        bool Passed(Vector3 at, int i)
        {
            var c = path[i];
            float d = Flat(c - at);
            if (d < PassWithin) return true;
            if (i == 0 || d > 1f) return false;
            var prev = path[i - 1];
            return (at.x - c.x) * (c.x - prev.x) + (at.z - c.z) * (c.z - prev.z) > 0;
        }

        /// <summary>Put her at <paramref name="p"/> (on the ground under it), turned toward
        /// <paramref name="dir"/>.</summary>
        /// <summary>The highest step up she takes in one frame, metres.</summary>
        public const float MaxStepUp = 0.5f;

        public static void Place(FrameContext f, Vector3 p, Vector3 dir, float turnRate = 6f)
        {
            var her = f.Her;
            // A step up at most (stairs, a threshold), and down as far as it falls. From 1.2 m over her feet,
            // every frame, she climbed a shelving unit board by board to its top, 8 m up
            // (R.E.P.O.).
            // Never on a thing that moves (a body the physics moves): what she lifted from under her feet
            // lifted her with it. There, the level's mesh floor, if any.
            if (f.GroundBelow(p + Vector3.up * MaxStepUp, MaxStepUp + 2f, out var hit))
            {
                if (hit.rigidbody == null || hit.rigidbody.isKinematic) p = hit.point;
                else if (NavPath.Floor(p, 1.5f, out var floor)) p = floor;
            }
            her.Position = p;
            her.Airborne = false;
            dir.y = 0;
            if (dir.sqrMagnitude > 0.0001f) her.Facing = Vector3.RotateTowards(her.Facing, dir.normalized, turnRate * f.DeltaTime, 0f);
        }

        static float Flat(Vector3 v) => new Vector3(v.x, 0, v.z).magnitude;
    }
}
