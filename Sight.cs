using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// What you can see: where the mesh has no way for her, she does not walk through walls (without this
    /// she did, inside the facility, and took the piece from your hands out of a wall).
    /// She goes where you do not see her instead.
    /// </summary>
    static class Sight
    {
        /// <summary>The game's walls-and-floors mask (<c>collidersAndRoomMaskAndDefault</c>), set every
        /// frame once the round exists; 0 before.</summary>
        public static int Walls;

        /// <summary>Farther than this from your eyes she is not seen, metres.</summary>
        const float Far = 80f;

        static readonly float[] Heights = { 0.3f, 1f, 1.5f };

        /// <summary>Whether you could see her standing at <paramref name="feet"/>: her feet, middle or
        /// head on your screen with no wall between.</summary>
        public static bool Seen(Vector3 feet)
        {
            var cam = Camera.main;
            if (cam == null) return false;
            var eye = cam.transform.position;
            foreach (float h in Heights)
            {
                var p = feet + Vector3.up * h;
                var v = cam.WorldToViewportPoint(p);
                if (v.z <= 0f || v.z > Far || v.x < -0.05f || v.x > 1.05f || v.y < -0.05f || v.y > 1.05f) continue;
                if (Walls == 0 || !Physics.Linecast(eye, p, Walls, QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        /// <summary>A straight line from <paramref name="a"/> to <paramref name="b"/> (feet) with no wall
        /// across it at her knees or her chest.</summary>
        public static bool Clear(Vector3 a, Vector3 b)
        {
            if (Walls == 0) return false;
            foreach (float h in new[] { 0.5f, 1.2f })
                if (Physics.Linecast(a + Vector3.up * h, b + Vector3.up * h, Walls, QueryTriggerInteraction.Ignore)) return false;
            return true;
        }

        /// <summary>
        /// A spot by <paramref name="goal"/> for her to come out at unseen: on a floor within reach of the
        /// goal's height, a straight line clear to it, out of your sight; false when there is none.
        /// </summary>
        public static bool HiddenSpotNear(Vector3 goal, out Vector3 spot)
        {
            spot = default;
            if (Walls == 0) return false;
            var cam = Camera.main;
            // Behind your back first: the directions turn from the far side of the camera.
            var away = cam != null ? -cam.transform.forward : Vector3.forward;
            away.y = 0;
            float start = Mathf.Atan2(away.z, away.x);
            foreach (float r in new[] { 2f, 3.5f, 5f })
                for (int i = 0; i < 12; i++)
                {
                    float a = start + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * (Mathf.PI / 6f);
                    var probe = goal + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                    // Her ground (with the floors you stood on): a grating is a floor, not a way down under it.
                    if (!Physics.Raycast(probe + Vector3.up * 1.5f, Vector3.down, out var hit, 4f, Floors.Mask != 0 ? Floors.Mask : Walls, QueryTriggerInteraction.Ignore)) continue;
                    var at = hit.point;
                    if (Mathf.Abs(at.y - goal.y) > 2.5f) continue;
                    if (!Clear(at, goal) || Seen(at)) continue;
                    spot = at;
                    return true;
                }
            return false;
        }
    }
}
