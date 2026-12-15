using System;
using System.Collections;
using System.Reflection;
using Astra.Sdk;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// The Company's counter (<c>DepositItemsDesk</c>) on Gordion: a piece she brings is put on it the way
    /// the desk's own trigger puts yours (<c>DepositItemsDesk.PlaceItemOnCounter</c>): at a spot on the
    /// counter, parented to the desk's container, and handed to the desk with
    /// <c>AddObjectToDeskServerRpc</c>, which opens its door and, after a while, takes what lies there and
    /// pays for it (<c>SellItemsOnServer</c>: the credits and the quota). The Company's moods stay the
    /// game's: one that must be woken up waits for you to ring its bell.
    /// </summary>
    static class Company
    {
        /// <summary>The counter holds at most this many (the desk's own limit).</summary>
        public const int CounterHolds = 150;
        /// <summary>The game's mask for the counter's surface (PlaceItemOnCounter's raycast).</summary>
        const int CounterMask = 1048640;

        static readonly GameType DepositItemsDesk = GameType.Find("DepositItemsDesk");
        static readonly Member<Component> DeskObjectsContainer = DepositItemsDesk.Member<Component>("deskObjectsContainer");
        static readonly Member<BoxCollider> TriggerCollider = DepositItemsDesk.Member<BoxCollider>("triggerCollider");
        static readonly Member<object> ItemsOnCounter = DepositItemsDesk.Member<object>("itemsOnCounter");
        static readonly Member<object> ItemProperties = Lethal.GrabbableObject.Member<object>("itemProperties");
        static readonly Member<float> VerticalOffset = Lethal.Item.Member<float>("verticalOffset");
        static readonly MethodInfo AddObjectToDeskServerRpc = Lethal.MethodNamed(DepositItemsDesk, "AddObjectToDeskServerRpc", 1);
        static readonly Type NetworkObject = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        static readonly Type NetworkObjectReference = Type.GetType("Unity.Netcode.NetworkObjectReference, Unity.Netcode.Runtime");

        public static void Probe() => _ = DeskObjectsContainer.Exists && TriggerCollider.Exists && ItemsOnCounter.Exists
            && ItemProperties.Exists && VerticalOffset.Exists && DepositItemsDesk.Exists;

        /// <summary>Everything this needs is in this game build.</summary>
        public static bool Works => AddObjectToDeskServerRpc != null && NetworkObject != null && NetworkObjectReference != null;

        public static Component Desk => Lethal.First(DepositItemsDesk) as Component;

        /// <summary>How many pieces the desk has taken and not yet bought.</summary>
        public static int OnCounter => Desk is Component d && ItemsOnCounter.Get(d) is IList l ? l.Count : 0;

        /// <summary>The counter holds as much as it can (the game counts what lies in the desk's container).</summary>
        public static bool Full
        {
            get
            {
                var desk = Desk;
                var container = desk != null ? DeskObjectsContainer.Get(desk) : null;
                return container != null && Lethal.GrabbableObject.ClrType != null
                    && container.GetComponentsInChildren(Lethal.GrabbableObject.ClrType).Length >= CounterHolds;
            }
        }

        /// <summary>Where she stands to put a piece on the counter: just before its near edge, seen from
        /// <paramref name="from"/> (the ship: the side you come from), on the floor.</summary>
        public static bool Stand(Vector3 from, out Vector3 at)
        {
            at = default;
            var desk = Desk;
            var box = desk != null ? TriggerCollider.Get(desk) : null;
            if (box == null) return false;
            var b = box.bounds;
            var edge = b.ClosestPoint(from);
            var away = from - edge;
            away.y = 0;
            if (away.sqrMagnitude > 1e-4f) edge += away.normalized * 0.7f;
            at = edge;
            at.y = b.min.y;
            if (Physics.Raycast(new Vector3(edge.x, b.min.y + 1f, edge.z), Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore))
                at = hit.point;
            return true;
        }

        /// <summary>Put <paramref name="item"/> on the counter at a spot of its own, and hand it to the desk.</summary>
        public static bool Place(Component item)
        {
            var desk = Desk;
            var box = desk != null ? TriggerCollider.Get(desk) : null;
            var container = desk != null ? DeskObjectsContainer.Get(desk) : null;
            if (box == null || container == null || item == null || !Works) return false;
            // As PlaceItemOnCounter: a random point of the trigger, dropped onto the counter's surface.
            var b = box.bounds;
            var p = new Vector3(UnityEngine.Random.Range(b.min.x, b.max.x), b.min.y, UnityEngine.Random.Range(b.min.z, b.max.z));
            if (Physics.Raycast(new Ray(p + Vector3.up * 3f, Vector3.down), out var hit, 8f, CounterMask, QueryTriggerInteraction.Collide))
                p = hit.point;
            if (ItemProperties.Get(item) is object props) p.y += VerticalOffset.Get(props);
            // As the game: the desk is told first, then the piece is set down on it. Told nothing, it
            // stays in her hands (the caller drops it).
            var net = item.GetComponent(NetworkObject);
            if (net == null) return false;
            object reference;
            try { reference = Activator.CreateInstance(NetworkObjectReference, net); }
            catch (Exception e)
            {
                PluginLog.WarnOnce("desk reference", "the Company's counter: no NetworkObjectReference for the piece: " + (e.InnerException ?? e).Message);
                return false;
            }
            if (!Lethal.Call(AddObjectToDeskServerRpc, desk, reference)) return false;
            var parent = container.transform;
            Haul.PlaceOn(item, parent, parent.InverseTransformPoint(p));
            return true;
        }
    }
}
