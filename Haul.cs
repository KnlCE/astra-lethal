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

        public static void Probe() => _ = IsHeld.Exists && IsInShipRoom.Exists && PropsContainer.Exists;

        /// <summary>Everything this needs is in this game build.</summary>
        public static bool Works =>
            ParentObject != null && HasHitGround != null && Grabbable != null && GrabbableToEnemies != null
            && FallTime != null && StartFallingPosition != null && TargetFloorPosition != null && FloorYRot != null
            && IsInFactory != null && EnablePhysics != null && EnableItemMeshes != null && GetItemFloorPosition != null
            && SetItemInElevator != null && DiscardHeldObject != null;

        public static bool Held(Component item) => item != null && IsHeld.Get(item);
        public static bool InShip(Component item) => item != null && IsInShipRoom.Get(item);

        /// <summary>You drop what you hold, as with the drop key (<c>DiscardHeldObject</c>): it falls in
        /// front of you, where she picks it up. The item you dropped, or null.</summary>
        public static Component YouDrop()
        {
            var you = LethalPlayer.Local;
            if (!(LethalPlayer.Held is Component item) || item == null || you == null) return null;
            return Lethal.Call(DiscardHeldObject, you, false, null, Vector3.zero, true) ? item : null;
        }

        /// <summary>She picks it up: it follows <paramref name="anchor"/>, hidden, nothing may take it.</summary>
        public static void PickUp(Component item, Transform anchor)
        {
            Lethal.Set(ParentObject, item, anchor);
            Lethal.Set(HasHitGround, item, false);
            Lethal.Call(EnablePhysics, item, false);
            Lethal.Call(EnableItemMeshes, item, false);
            Lethal.Set(Grabbable, item, false);
            Lethal.Set(GrabbableToEnemies, item, false);
        }

        /// <summary>She drops it where she is (<paramref name="inside"/> the facility or not): it falls to
        /// the floor and is anyone's again.</summary>
        public static void Drop(Component item, Vector3 at, bool inside)
        {
            var props = Lethal.Round is object r ? PropsContainer.Get(r) : null;
            Let(item, props, at, inside);
        }

        /// <summary>She puts it down in the ship, at <paramref name="at"/>: the ship's from now on.</summary>
        public static void PutInShip(Component item, Vector3 at)
        {
            Let(item, LethalWorld.ShipFloor, at, false);
            var you = LethalPlayer.Local;
            // Counted as a player's drop in the ship counts it: the round's scrap, the HUD's quota.
            if (you != null) Lethal.Call(SetItemInElevator, you, true, true, item);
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
            Lethal.Set(Grabbable, item, true);
            Lethal.Set(GrabbableToEnemies, item, true);
        }
    }
}
