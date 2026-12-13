using Astra.Repo.Shared;
using Astra.Sdk;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// Her walk while this integration walks her itself (a carry, boarding the ship, walking up to you).
    /// Across, she walks by the shared <see cref="Walker"/>, which steps her by the SDK's <see cref="Gait"/>:
    /// she picks up speed, slows into a sharp turn and into a stop, one gait for her whatever she walks
    /// for. The walker puts her on the ground under each step at once, so a drop off a ledge was a cut
    /// and never <see cref="Her.Airborne"/> (live check 2026-12-12: she dropped off ledges with no fall). Here a drop
    /// of more than <see cref="FallOver"/> is a fall with gravity, airborne after <see cref="AirAfter"/> as
    /// the foundation's follower is, until she lands. A step up stays the walker's (at most
    /// <see cref="Walker.MaxStepUp"/> a frame). The foundation's footing helper (0.11.1) takes the height
    /// over: then this goes.
    /// </summary>
    sealed class Feet
    {
        const float Gravity = 9.81f;
        /// <summary>A drop this high or more is a fall, metres.</summary>
        const float FallOver = 0.4f;
        /// <summary>Falling this long she is airborne (the foundation's follower's own), seconds.</summary>
        const float AirAfter = 0.12f;
        /// <summary>How far down she looks for ground under a step, metres.</summary>
        const float LookDown = 30f;

        float fall, air;

        /// <summary>A fall is under way.</summary>
        public bool Falling => fall < 0f;

        /// <summary>She landed or was put somewhere: no fall under way.</summary>
        public void Reset()
        {
            fall = 0f;
            air = 0f;
        }

        /// <summary>Put her at <paramref name="p"/> at once (she comes out there), on the ground under it.</summary>
        public void Put(FrameContext f, Vector3 p, Vector3 dir)
        {
            if (f.GroundBelow(p + Vector3.up * Walker.MaxStepUp, Walker.MaxStepUp + LookDown, out var hit)) p.y = hit.point.y;
            Reset();
            f.Her.Position = p;
            f.Her.Airborne = false;
            Newer.Cut(f.Her);
            dir.y = 0;
            if (dir.sqrMagnitude > 0.0001f) f.Her.Facing = dir.normalized;
        }

        /// <summary>One frame of the walker's path at <paramref name="pace"/> metres a second, by her gait;
        /// true once she is at its end, landed.</summary>
        public bool Step(FrameContext f, Walker walker, float pace)
        {
            var her = f.Her;
            float? from = her.Placed ? her.Position.y : (float?)null;
            bool done = walker.Step(f, pace);
            Settle(f, her.Position, from);
            return done && !Falling;
        }

        /// <summary>One frame of a straight walk to <paramref name="to"/> (near, nothing between) at
        /// <paramref name="pace"/> by her gait, slowing into a stop there; true once she stands there.</summary>
        public bool StepTo(FrameContext f, Vector3 to, float pace)
        {
            var her = f.Her;
            float? from = her.Placed ? her.Position.y : (float?)null;
            bool there = Walker.StepTo(f, to, pace);
            Settle(f, her.Position, from);
            return there && !Falling;
        }

        /// <summary>Her at <paramref name="p"/> across without a step of her gait (she stands, turned toward
        /// <paramref name="dir"/>): on the ground under it or falling to it.</summary>
        public void Place(FrameContext f, Vector3 p, Vector3 dir, float turnRate = 6f)
        {
            var her = f.Her;
            Settle(f, p, her.Placed ? her.Position.y : (float?)null);
            dir.y = 0;
            if (dir.sqrMagnitude > 0.0001f) her.Facing = Vector3.RotateTowards(her.Facing, dir.normalized, turnRate * f.DeltaTime, 0f);
        }

        /// <summary>Her at <paramref name="p"/> across, her height from <paramref name="from"/> (where she
        /// was; none: not placed yet) onto the ground under it, falling when that is a drop.</summary>
        void Settle(FrameContext f, Vector3 p, float? from)
        {
            var her = f.Her;
            float y = p.y;
            // Never on a thing that moves (a body the physics moves): there, the mesh's floor, as the walker does.
            if (f.GroundBelow(p + Vector3.up * Walker.MaxStepUp, Walker.MaxStepUp + LookDown, out var hit))
            {
                float ground = hit.point.y;
                if ((hit.rigidbody != null && !hit.rigidbody.isKinematic) && NavPath.Floor(p, 1.5f, out var floor)) ground = floor.y;
                float top = from ?? ground;
                if (top - ground > FallOver || Falling)
                {
                    fall -= Gravity * f.DeltaTime;
                    y = top + fall * f.DeltaTime;
                    air += f.DeltaTime;
                    if (y <= ground)
                    {
                        y = ground;
                        Reset();
                    }
                }
                else
                {
                    y = ground;
                    Reset();
                }
            }
            else Reset();
            her.Position = new Vector3(p.x, y, p.z);
            her.Airborne = air > AirAfter;
        }
    }
}
