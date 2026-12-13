using System.Reflection;
using Astra.Sdk;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// What happens to a real item of the game while she carries it, done the way the game's own code
    /// does it:
    /// <list type="bullet">
    /// <item>picked up as a hoarding bug picks one up (<c>HoarderBugAI.GrabItem</c>): it follows an
    /// anchor (<c>parentObject</c>, which <c>GrabbableObject.LateUpdate</c> follows), its colliders off.
    /// Its own meshes are hidden as well; she shows a look-only copy in her hand (<see cref="Look"/>);</item>
    /// <item>dropped as the bug drops one (<c>DropItem</c>): back into the props, falling to the floor;</item>
    /// <item>put down in the ship as a player drops one there (<c>PlayerControllerB.SetObjectAsNoLongerHeld</c>
    /// with <c>SetItemInElevator</c>): it is the ship's, counted in the round's scrap and the quota on the
    /// HUD, and kept when the ship leaves (<c>RoundManager.DespawnPropsAtEndOfRound</c> keeps what is in
    /// the ship room).</item>
    /// </list>
    /// Only in a game you host alone: nobody else's copy of the world needs telling.
    /// </summary>
    static class Haul
    {
        static readonly FieldInfo ParentObject = Lethal.Field(Lethal.GrabbableObject, "parentObject");
        static readonly FieldInfo HasHitGround = Lethal.Field(Lethal.GrabbableObject, "hasHitGround");
        static readonly FieldInfo Grabbable = Lethal.Field(Lethal.GrabbableObject, "grabbable");
        static readonly FieldInfo GrabbableToEnemies = Lethal.Field(Lethal.GrabbableObject, "grabbableToEnemies");
        static readonly FieldInfo FallTime = Lethal.Field(Lethal.GrabbableObject, "fallTime");
        static readonly FieldInfo StartFallingPosition = Lethal.Field(Lethal.GrabbableObject, "startFallingPosition");
        static readonly FieldInfo TargetFloorPosition = Lethal.Field(Lethal.GrabbableObject, "targetFloorPosition");
        static readonly FieldInfo FloorYRot = Lethal.Field(Lethal.GrabbableObject, "floorYRot");
        static readonly FieldInfo IsInFactory = Lethal.Field(Lethal.GrabbableObject, "isInFactory");
        static readonly Member<bool> IsHeld = Lethal.GrabbableObject.Member<bool>("isHeld");
        static readonly Member<bool> IsInShipRoom = Lethal.GrabbableObject.Member<bool>("isInShipRoom");
        static readonly MethodInfo EnablePhysics = Lethal.Method(Lethal.GrabbableObject, "EnablePhysics", false, typeof(bool));
        static readonly MethodInfo EnableItemMeshes = Lethal.Method(Lethal.GrabbableObject, "EnableItemMeshes", false, typeof(bool));
        static readonly MethodInfo GetItemFloorPosition = Lethal.Method(Lethal.GrabbableObject, "GetItemFloorPosition", false, typeof(Vector3));
        static readonly MethodInfo SetItemInElevator = Lethal.MethodNamed(Lethal.PlayerControllerB, "SetItemInElevator", 3);
        static readonly MethodInfo DiscardHeldObject = Lethal.MethodNamed(Lethal.PlayerControllerB, "DiscardHeldObject", 4);
        static readonly Member<Transform> PropsContainer = Lethal.StartOfRound.Member<Transform>("propsContainer");
        static readonly Member<Collider> ShipBounds = Lethal.StartOfRound.Member<Collider>("shipBounds");
        static readonly Member<bool> GrabbableNow = Lethal.GrabbableObject.Member<bool>("grabbable");
        static readonly Member<bool> GrabbableToEnemiesNow = Lethal.GrabbableObject.Member<bool>("grabbableToEnemies");
        static readonly MethodInfo CollectNewScrapForThisRound = Lethal.MethodNamed(Lethal.RoundManager, "CollectNewScrapForThisRound", 1);

        /// <summary>What an item allowed before she picked it up (its prefab may say nobody, or no creature,
        /// may take it): given back when she lets go.</summary>
        static readonly System.Collections.Generic.Dictionary<Component, (bool you, bool creatures)> allowed =
            new System.Collections.Generic.Dictionary<Component, (bool, bool)>();

        public static void Probe() => _ = IsHeld.Exists && IsInShipRoom.Exists && PropsContainer.Exists && ShipBounds.Exists;

        /// <summary>A point is in the ship's room (the game tests a body a quarter metre above its feet).</summary>
        public static bool InShipRoom(Vector3 feet)
        {
            var room = LethalWorld.ShipRoom;
            return room != null && room.bounds.Contains(feet + Vector3.up * 0.5f);
        }

        /// <summary>Everything this needs is in this game build.</summary>
        public static bool Works =>
            ParentObject != null && HasHitGround != null && Grabbable != null && GrabbableToEnemies != null
            && FallTime != null && StartFallingPosition != null && TargetFloorPosition != null && FloorYRot != null
            && IsInFactory != null && EnablePhysics != null && EnableItemMeshes != null && GetItemFloorPosition != null
            && SetItemInElevator != null && DiscardHeldObject != null;

        public static bool Held(Component item) => item != null && IsHeld.Get(item);
        public static bool InShip(Component item) => item != null && IsInShipRoom.Get(item);

        /// <summary>Still falling to the floor after a drop (the game moves it there over a moment).</summary>
        public static bool Falling(Component item) => item != null && FallTime.GetValue(item) is float t && t < 1f;

        /// <summary>You set down what you hold at your feet, a step ahead (<c>DiscardHeldObject</c> with a
        /// place, as when you put an item on a shelf), where she picks it up. Not the drop key's own drop:
        /// in the live check of 2026-12-13 that put a piece dropped in the facility on the moon by the ship,
        /// twice. The item you set down, or null.</summary>
        public static Component YouDrop()
        {
            var you = LethalPlayer.Local;
            var body = LethalPlayer.Body;
            if (!(LethalPlayer.Held is Component item) || item == null || you == null || body == null) return null;
            var ahead = body.forward;
            ahead.y = 0;
            ahead = ahead.sqrMagnitude > 1e-4f ? ahead.normalized * 0.6f : Vector3.zero;
            // The game's own floor under that point (its mask, the item's height above the floor).
            var place = body.position;
            try { place = (Vector3)GetItemFloorPosition.Invoke(item, new object[] { body.position + ahead + Vector3.up }); }
            catch (System.Exception) { }
            if (Mathf.Abs(place.y - body.position.y) > 1.5f) place = body.position + Vector3.up * 0.1f;
            // The game falls a dropped item from where its transform is to its floor. In the live check of
            // 2026-12-13 the transform of the item in your hand was by the ship, not in your hand: it fell
            // from there for ten seconds. It falls from just above its place instead.
            var was = item.transform.position;
            var held = item.transform.parent;
            item.transform.position = place + Vector3.up * 0.25f;
            if (!Lethal.Call(DiscardHeldObject, you, true, null, place, false)) return null;
            PluginLog.Info($"carry: you set it down at ({place.x:0.0}, {place.y:0.0}, {place.z:0.0}), you at ({body.position.x:0.0}, {body.position.y:0.0}, {body.position.z:0.0}); in your hand the game had it at ({was.x:0.0}, {was.y:0.0}, {was.z:0.0}) under '{(held != null ? held.name : "-")}'");
            return item;
        }

        /// <summary>She picks it up: it follows <paramref name="anchor"/>, hidden, nothing may take it.</summary>
        public static void PickUp(Component item, Transform anchor)
        {
            allowed[item] = (GrabbableNow.Get(item, true), GrabbableToEnemiesNow.Get(item, true));
            Lethal.Set(ParentObject, item, anchor);
            Lethal.Set(HasHitGround, item, false);
            Lethal.Call(EnablePhysics, item, false);
            Lethal.Call(EnableItemMeshes, item, false);
            Lethal.Set(Grabbable, item, false);
            Lethal.Set(GrabbableToEnemies, item, false);
        }

        /// <summary>She drops it where she is (<paramref name="inside"/> the facility or not): it falls to
        /// the floor and is anyone's again. As your own drop (<c>DiscardHeldObject</c>): in the ship's room
        /// it is the ship's; in the ship but outside its room (the ramp) it rides the ship.</summary>
        public static void Drop(Component item, Vector3 at, bool inside)
        {
            if (!inside && InShipRoom(at))
            {
                PutInShip(item, at);
                return;
            }
            var r = Lethal.Round;
            var hull = r != null ? ShipBounds.Get(r) : null;
            if (!inside && hull != null && hull.bounds.Contains(at + Vector3.up * 0.5f))
            {
                Let(item, LethalWorld.ShipFloor, at, false);
                var you = LethalPlayer.Local;
                if (you != null) Lethal.Call(SetItemInElevator, you, false, true, item);
                return;
            }
            // Out of the ship (she took it from there to sell, and could not): it is not the ship's any more.
            var who = LethalPlayer.Local;
            if (who != null) Lethal.Call(SetItemInElevator, who, false, false, item);
            Let(item, r != null ? PropsContainer.Get(r) : null, at, inside);
        }

        /// <summary>She puts it down in the ship, at <paramref name="at"/>: the ship's from now on.</summary>
        public static void PutInShip(Component item, Vector3 at)
        {
            Let(item, LethalWorld.ShipFloor, at, false);
            var you = LethalPlayer.Local;
            // Counted as a player's drop in the ship counts it: the round's scrap, the HUD's quota.
            if (you != null) Lethal.Call(SetItemInElevator, you, true, true, item);
            // And the HUD's "new scrap" display, as GrabbableObject.DiscardItem does for a drop in the room.
            if (Lethal.Rounds is object rounds) Lethal.Call(CollectNewScrapForThisRound, rounds, item);
        }

        static void Let(Component item, Transform parent, Vector3 at, bool inside)
        {
            if (item == null) return;
            Lethal.Set(ParentObject, item, null);
            var t = item.transform;
            if (parent != null) t.SetParent(parent, true);
            t.position = at + Vector3.up * 0.5f;
            Lethal.Call(EnablePhysics, item, true);
            Lethal.Call(EnableItemMeshes, item, true);
            Lethal.Set(IsInFactory, item, inside);
            Lethal.Set(FallTime, item, 0f);
            var p = t.parent;
            Vector3 floor = at;
            if (GetItemFloorPosition != null)
            {
                try { floor = (Vector3)GetItemFloorPosition.Invoke(item, new object[] { t.position }); }
                catch { floor = at; }
            }
            Lethal.Set(StartFallingPosition, item, p != null ? p.InverseTransformPoint(t.position) : t.position);
            Lethal.Set(TargetFloorPosition, item, p != null ? p.InverseTransformPoint(floor) : floor);
            Lethal.Set(FloorYRot, item, -1);
            GiveBack(item);
        }

        static void GiveBack(Component item)
        {
            var was = allowed.TryGetValue(item, out var a) ? a : (you: true, creatures: true);
            allowed.Remove(item);
            Lethal.Set(Grabbable, item, was.you);
            Lethal.Set(GrabbableToEnemies, item, was.creatures);
        }

        static readonly FieldInfo IsHeldField = Lethal.Field(Lethal.GrabbableObject, "isHeld");
        static readonly FieldInfo IsPocketed = Lethal.Field(Lethal.GrabbableObject, "isPocketed");
        static readonly MethodInfo OnPlaceObject = Lethal.Method(Lethal.GrabbableObject, "OnPlaceObject", false);

        /// <summary>She sets it down ON something (the Company's counter), at <paramref name="local"/> in
        /// <paramref name="parent"/>'s space: as the game places a held item (<c>PlayerControllerB.PlaceGrabbableObject</c>).</summary>
        public static void PlaceOn(Component item, Transform parent, Vector3 local)
        {
            if (item == null || parent == null) return;
            Lethal.Call(EnablePhysics, item, true);
            Lethal.Call(EnableItemMeshes, item, true);
            Lethal.Set(IsHeldField, item, false);
            Lethal.Set(IsPocketed, item, false);
            var you = LethalPlayer.Local;
            if (you != null) Lethal.Call(SetItemInElevator, you, false, false, item);
            Lethal.Set(ParentObject, item, null);
            var t = item.transform;
            t.SetParent(parent, true);
            Lethal.Set(StartFallingPosition, item, t.localPosition);
            t.localPosition = local;
            Lethal.Set(TargetFloorPosition, item, local);
            Lethal.Set(FallTime, item, 0f);
            Lethal.Set(IsInFactory, item, false);
            GiveBack(item);
            Lethal.Call(OnPlaceObject, item);
        }
    }
}
