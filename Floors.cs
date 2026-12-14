using System.Collections.Generic;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// The floor you stand on is a floor for her too. The game's walls-and-floors mask
    /// (<c>collidersAndRoomMaskAndDefault</c>) may leave out the layer of a floor you walk on (she fell
    /// through the ship's floor over and over, and her follower put her back each time): the layer under
    /// your feet is added to her ground, and the log says which.
    /// Only a layer your own body collides with is a floor: the game keeps invisible boxes that are
    /// not triggers (its scan nodes, line-of-sight blockers, ladder zones) on layers the player walks
    /// through, and without this rule she stood on top of them.
    /// </summary>
    static class Floors
    {
        /// <summary>Her ground: the game's walls-and-floors mask and the layers of the floors you stood on,
        /// set every frame once the round exists (0 before).</summary>
        public static int Mask;

        /// <summary>The floor under <paramref name="p"/>: the first of her ground from half a metre over it
        /// down to <paramref name="reach"/> under it.</summary>
        public static bool Under(Vector3 p, float reach, out RaycastHit hit)
        {
            hit = default;
            return Mask != 0 && Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out hit, reach + 0.5f, Mask, QueryTriggerInteraction.Ignore);
        }

        static readonly HashSet<int> added = new HashSet<int>();
        static int extra;
        static int notFloors = -1;
        static int solidFor = -1, solid;

        /// <summary>The layers to add to the game's mask: those of the floors you stood on.</summary>
        public static int Extra(Transform you, int mask)
        {
            if (you == null) return extra;
            if (notFloors == -1) notFloors = Layers("Player", "PlayerRagdoll", "Props", "Enemies", "PhysicsObject", "Ignore Raycast", "UI");
            int body = you.gameObject.layer;
            if (body != solidFor)
            {
                solidFor = body;
                solid = Solid(body);
            }
            if (Physics.Raycast(you.position + Vector3.up * 0.5f, Vector3.down, out var hit, 1.2f, solid & ~notFloors, QueryTriggerInteraction.Ignore))
            {
                int layer = hit.collider.gameObject.layer;
                if ((mask & (1 << layer)) == 0 && added.Add(layer))
                {
                    extra |= 1 << layer;
                    PluginLog.Info($"ground: the floor under you, '{hit.collider.name}' on layer {layer} ({LayerMask.LayerToName(layer)}), is not in the game's mask: a floor for her too");
                }
            }
            return extra;
        }

        /// <summary>The layers a body on <paramref name="layer"/> collides with (the physics settings' matrix).</summary>
        static int Solid(int layer)
        {
            int m = 0;
            for (int l = 0; l < 32; l++)
                if (!Physics.GetIgnoreLayerCollision(layer, l)) m |= 1 << l;
            return m;
        }

        static int Layers(params string[] names)
        {
            int m = 0;
            foreach (var n in names)
            {
                int l = LayerMask.NameToLayer(n);
                if (l >= 0) m |= 1 << l;
            }
            return m;
        }
    }
}
