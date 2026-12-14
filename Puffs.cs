using Astra.Sdk;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// Her puff, wherever this integration moves her more than a step at once: up beside you out of your sight,
    /// through the facility's doors, past a door that is a wall to her, up into the ship. It is the foundation
    /// follower's: she vanishes in her smoke where she stands (<c>teleport_out</c>), is put at its end
    /// <see cref="Vanish"/> later and appears there in another (<c>teleport_in</c>), and <see cref="Done"/> after
    /// that its smoke is let go (<c>teleport_done</c>). Put somewhere without it, she was seen to vanish and
    /// stand elsewhere with no smoke. Only her first placement has none: she is nowhere to vanish from.
    /// One her, one puff at a time; her brain runs <see cref="Tick"/> first every frame.
    /// </summary>
    static class Puffs
    {
        /// <summary>From vanishing to being put at its end (the dress smoke's own swap lead), and from then to
        /// letting its smoke go, seconds: the foundation follower's.</summary>
        const float Vanish = 0.12f, Done = 1f;

        static float inAt = -1f, doneAt = -1f;
        static Vector3 to, facing;
        static Feet by;

        /// <summary>She has vanished and is not put at its end yet.</summary>
        public static bool Active => inAt >= 0f;

        /// <summary>
        /// She vanishes where she stands and appears at <paramref name="at"/>, turned along
        /// <paramref name="dir"/>, <see cref="Vanish"/> later, on the ground under it (<paramref name="feet"/>'s:
        /// its fall and its doors are over). <paramref name="why"/> goes to the log.
        /// </summary>
        public static void Start(FrameContext f, Feet feet, Vector3 at, Vector3 dir, string why)
        {
            var from = f.Her.Position;
            PluginLog.Info($"puff: {why}: from ({from.x:0.0}, {from.y:0.0}, {from.z:0.0}) to ({at.x:0.0}, {at.y:0.0}, {at.z:0.0}), {Vector3.Distance(from, at):0.0} m");
            f.Cues.Trigger("teleport_out");
            f.Params.Set("speed", 0f);
            inAt = Time.time + Vanish;
            doneAt = -1f; // an arrival still settling: its teleport_done would cut this puff short
            to = at;
            facing = dir;
            by = feet;
        }

        /// <summary>
        /// Every frame, before anything moves her: her arrival once it is due, and its smoke let go. True while
        /// she is vanished and on the frame she appears (nothing else moves her then).
        /// </summary>
        public static bool Tick(FrameContext f)
        {
            if (doneAt >= 0f && Time.time >= doneAt)
            {
                doneAt = -1f;
                f.Cues.Trigger("teleport_done");
            }
            if (inAt < 0f) return false;
            f.Params.Set("speed", 0f);
            f.Her.Airborne = false;
            if (Time.time < inAt) return true;
            inAt = -1f;
            (by ?? new Feet()).Put(f, to, facing);
            by = null;
            // Raised with her new place: the engine throws it where this frame puts her.
            f.Cues.Trigger("teleport_in");
            doneAt = Time.time + Done;
            return true;
        }
    }
}
