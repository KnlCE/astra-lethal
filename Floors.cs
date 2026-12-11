using System.Collections.Generic;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// The floor you stand on is a floor for her too. The game's walls-and-floors mask
    /// (<c>collidersAndRoomMaskAndDefault</c>) may leave out the layer of a floor you walk on (in the live
    /// check of 2026-12-11 she fell through the ship's floor over and over, and her follower put her
    /// back each time): the layer under your feet is added to her ground, and the log says which.
    /// </summary>
    static class Floors
    {
        static readonly HashSet<int> added = new HashSet<int>();
        static int extra;
        static int notFloors = -1;

        /// <summary>The layers to add to the game's mask: those of the floors you stood on.</summary>
        public static int Extra(Transform you, int mask)
        {
            if (you == null) return extra;
            if (notFloors == -1) notFloors = Layers("Player", "PlayerRagdoll", "Props", "Enemies", "PhysicsObject", "Ignore Raycast", "UI");
            if (Physics.Raycast(you.position + Vector3.up * 0.5f, Vector3.down, out var hit, 1.2f, ~notFloors, QueryTriggerInteraction.Ignore))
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
