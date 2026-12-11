using Astra.Sdk;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// How she goes about the job with you. Every ordinary frame is the foundation's follower (walking
    /// the moon and the facility, appearing beside you after a door of the facility or the ship's
    /// teleporter). This brain adds what Astra's AI asks through Astra Link (<see cref="Orders"/>): wait
    /// where she stands, walk up to you, follow again.
    /// </summary>
    sealed class LethalBrain : IBrain
    {
        /// <summary>Walking up to you, she stops this close, metres.</summary>
        const float ArriveDistance = 1.6f;
        /// <summary>Her pace walking up to you, metres a second.</summary>
        const float WalkSpeed = 3f;

        readonly Orders orders;
        readonly Carry carry;
        // Where the ship was last frame: it moves when it lands and when it leaves.
        Vector3 shipWas;
        Quaternion shipTurnWas = Quaternion.identity;
        bool shipKnown;

        public LethalBrain(Orders orders, Carry carry)
        {
            this.orders = orders;
            this.carry = carry;
        }

        public void Step(FrameContext f)
        {
            orders.Check(LethalPlayer.Local);
            Ride(f);
            // Carrying for you is all she does while she does it.
            if (!carry.Step(f)) Decide(f);
            orders.HerPlaced = f.Her.Placed;
            orders.HerPosition = f.Her.Position;
        }

        void Decide(FrameContext f)
        {
            var her = f.Her;
            if (f.Player == null || !her.Placed)
            {
                f.Default.Step(f);
                return;
            }
            var player = f.Player.Value;
            switch (orders.Current)
            {
                case Orders.Mode.Stay:
                    // Far from her (you went through a door of the facility, or were teleported): the place
                    // she waits in is another part of the world, and she comes along as usual.
                    if (Flat(player.Feet - her.Position) > f.Follow.TeleportDistance) orders.Follow();
                    else
                    {
                        f.Hold(player.Feet);
                        return;
                    }
                    break;
                case Orders.Mode.Come:
                    if (orders.ComeExpired || WalkUp(f, player)) orders.Arrived();
                    return;
            }
            f.Default.Step(f);
        }

        /// <summary>
        /// One frame of walking up to you. True when she is there, or cannot walk on (a wall or a ledge in
        /// the way): she then follows as usual. Farther than the follower's start she walks with the
        /// follower, which comes to you anyway (and appears beside you from far away).
        /// </summary>
        static bool WalkUp(FrameContext f, PlayerInfo player)
        {
            var her = f.Her;
            var to = player.Feet - her.Position;
            to.y = 0;
            float dist = to.magnitude;
            if (dist <= ArriveDistance) return true;
            if (dist > f.Follow.FollowStart)
            {
                f.Default.Step(f);
                return false;
            }
            var dir = to / dist;
            float step = Mathf.Min(dist - ArriveDistance + 0.05f, WalkSpeed * f.DeltaTime);
            if (f.Raycast(her.Position + Vector3.up * 0.5f, dir, step + 0.3f, out _) ||
                f.Raycast(her.Position + Vector3.up * 1.2f, dir, step + 0.3f, out _))
                return true;
            var next = her.Position + dir * step;
            if (!f.GroundBelow(next + Vector3.up, 2.5f, out var hit)) return true;
            her.Position = hit.point;
            her.Airborne = false;
            if (dir.sqrMagnitude > 0.01f) her.Facing = Vector3.RotateTowards(her.Facing, dir, 3f * f.DeltaTime, 0f);
            return false;
        }

        /// <summary>The ship moves (landing, leaving) and the follower knows no moving floor: in the ship she
        /// moves with it, as you do (the game carries you on <c>elevatorTransform</c>).</summary>
        void Ride(FrameContext f)
        {
            var ship = LethalWorld.ShipFloor;
            if (ship == null)
            {
                shipKnown = false;
                return;
            }
            var her = f.Her;
            if (shipKnown && her.Placed && (ship.position != shipWas || ship.rotation != shipTurnWas))
            {
                var local = Quaternion.Inverse(shipTurnWas) * (her.Position - shipWas);
                var now = ship.position + ship.rotation * local;
                var hull = LethalWorld.ShipHull;
                if (hull != null && hull.bounds.Contains(now + Vector3.up * 0.5f))
                {
                    her.Position = now;
                    her.Facing = ship.rotation * Quaternion.Inverse(shipTurnWas) * her.Facing;
                }
            }
            shipWas = ship.position;
            shipTurnWas = ship.rotation;
            shipKnown = true;
        }

        static float Flat(Vector3 v) => new Vector3(v.x, 0, v.z).magnitude;
    }
}
