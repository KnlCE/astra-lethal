using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Astra.Sdk;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// How this plugin reaches Lethal Company's own code: by NAME, at run time (<see cref="GameType"/>
    /// for fields and properties, <see cref="Method"/> for the few methods it calls), never by
    /// compiling against the game's assemblies, so a machine without the game builds it. Every name is
    /// listed in <c>members.tsv</c> and checked against an installed game (README, "Check the game's
    /// names").
    /// </summary>
    static class Lethal
    {
        public static readonly GameType StartOfRound = GameType.Find("StartOfRound");
        public static readonly GameType TimeOfDay = GameType.Find("TimeOfDay");
        public static readonly GameType RoundManager = GameType.Find("RoundManager");
        public static readonly GameType GameNetworkManager = GameType.Find("GameNetworkManager");
        public static readonly GameType PlayerControllerB = GameType.Find("PlayerControllerB");
        public static readonly GameType GrabbableObject = GameType.Find("GrabbableObject");
        public static readonly GameType Item = GameType.Find("Item");
        public static readonly GameType SelectableLevel = GameType.Find("SelectableLevel");
        public static readonly GameType EnemyAI = GameType.Find("EnemyAI");
        public static readonly GameType EnemyType = GameType.Find("EnemyType");
        public static readonly GameType Terminal = GameType.Find("Terminal");
        public static readonly GameType HangarShipDoor = GameType.Find("HangarShipDoor");
        public static readonly GameType ShipTeleporter = GameType.Find("ShipTeleporter");
        public static readonly GameType InteractTrigger = GameType.Find("InteractTrigger");
        public static readonly GameType TerminalAccessibleObject = GameType.Find("TerminalAccessibleObject");
        public static readonly GameType Turret = GameType.Find("Turret");
        public static readonly GameType Landmine = GameType.Find("Landmine");
        public static readonly GameType SpikeRoofTrap = GameType.Find("SpikeRoofTrap");

        /// <summary>The round's manager (null in the main menu).</summary>
        public static object Round => StartOfRound.Static<object>("Instance");
        public static object Time => TimeOfDay.Static<object>("Instance");
        public static object Rounds => RoundManager.Static<object>("Instance");
        public static object Network => GameNetworkManager.Static<object>("Instance");

        static readonly List<string> missing = new List<string>();

        /// <summary>Every method lookup that missed, once each (the methods' half of
        /// <see cref="GameType.Missing"/>).</summary>
        public static IReadOnlyList<string> MissingMethods
        {
            get { lock (missing) return missing.ToArray(); }
        }

        static void Missed(string what)
        {
            lock (missing)
            {
                if (!missing.Contains(what)) missing.Add(what);
            }
        }

        /// <summary>A method with exactly these parameter types, public or not, or null (recorded in
        /// <see cref="MissingMethods"/>).</summary>
        public static MethodInfo Method(GameType type, string name, bool isStatic, params Type[] parameters)
        {
            MethodInfo m = null;
            try
            {
                var flags = (isStatic ? BindingFlags.Static : BindingFlags.Instance) | BindingFlags.Public | BindingFlags.NonPublic;
                m = type.ClrType?.GetMethod(name, flags, null, parameters, null);
            }
            catch
            {
                m = null;
            }
            if (m == null) Missed("method " + (type.ClrType?.Name ?? "<missing type>") + "." + name);
            return m;
        }

        /// <summary>The instance method of this name with <paramref name="arity"/> parameters, public or
        /// not, or null (recorded in <see cref="MissingMethods"/>): for a method whose parameter types are
        /// the game's or its network library's own.</summary>
        public static MethodInfo MethodNamed(GameType type, string name, int arity)
        {
            MethodInfo found = null;
            try
            {
                var t = type.ClrType;
                if (t != null)
                    foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                        if (m.Name == name && m.GetParameters().Length == arity) { found = m; break; }
            }
            catch
            {
                found = null;
            }
            if (found == null) Missed("method " + (type.ClrType?.Name ?? "<missing type>") + "." + name + "/" + arity);
            return found;
        }

        /// <summary>An instance field, public or not, to WRITE (a read goes through
        /// <see cref="GameType.Member{T}"/>), or null (recorded in <see cref="MissingMethods"/>).</summary>
        public static FieldInfo Field(GameType type, string name)
        {
            FieldInfo f = null;
            for (var t = type.ClrType; t != null && f == null; t = t.BaseType)
                f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) Missed("field " + (type.ClrType?.Name ?? "<missing type>") + "." + name);
            return f;
        }

        /// <summary>Call <paramref name="m"/>; false (and the reason logged once) when it is missing or
        /// throws. The game's own code may throw on a state it never expected: that must cost one call,
        /// never the frame or the SDK's handler.</summary>
        public static bool Call(MethodInfo m, object target, params object[] args)
        {
            if (m == null) return false;
            try
            {
                m.Invoke(target, args);
                return true;
            }
            catch (Exception e)
            {
                PluginLog.WarnOnce("call " + m.DeclaringType?.Name + "." + m.Name, $"{m.DeclaringType?.Name}.{m.Name} threw: {(e.InnerException ?? e).Message}");
                return false;
            }
        }

        /// <summary>Set a field; false when it is missing or the value does not fit.</summary>
        public static bool Set(FieldInfo f, object target, object value)
        {
            if (f == null || target == null) return false;
            try
            {
                f.SetValue(target, value);
                return true;
            }
            catch (Exception e)
            {
                PluginLog.WarnOnce("set " + f.Name, $"setting {f.DeclaringType?.Name}.{f.Name} failed: {e.Message}");
                return false;
            }
        }

        /// <summary>An enum or number member read as an int (<see cref="Member{T}"/> reads a boxed enum
        /// as its fallback for <c>int</c>).</summary>
        public static int Int(Member<object> m, object instance, int fallback)
        {
            var v = m.Get(instance);
            if (v == null) return fallback;
            try { return Convert.ToInt32(v); }
            catch { return fallback; }
        }

        /// <summary>Every live object of a game type in the loaded scenes (none when the type is missing).</summary>
        public static UnityEngine.Object[] All(GameType type)
        {
            var t = type.ClrType;
            if (t == null) return Array.Empty<UnityEngine.Object>();
            try { return UnityEngine.Object.FindObjectsOfType(t); }
            catch { return Array.Empty<UnityEngine.Object>(); }
        }

        /// <summary>The first live object of a game type, or null.</summary>
        public static UnityEngine.Object First(GameType type)
        {
            var t = type.ClrType;
            if (t == null) return null;
            try { return UnityEngine.Object.FindObjectOfType(t); }
            catch { return null; }
        }

        /// <summary>A list member's items (null-safe; a Unity object destroyed is left out).</summary>
        public static IEnumerable<object> Items(IList list)
        {
            if (list == null) yield break;
            for (int i = 0; i < list.Count; i++)
            {
                var o = list[i];
                if (o is UnityEngine.Object u && u == null) continue;
                if (o != null) yield return o;
            }
        }

        /// <summary>Make every lookup once, so a name this game build lacks is in the start's list.</summary>
        public static void Probe()
        {
            LethalWorld.Probe();
            Scrap.Probe();
            Threats.Probe();
            Ship.Probe();
            Facility.Probe();
            Store.Probe();
            Doors.Probe();
            DoorLocks.Probe();
            Haul.Probe();
            Company.Probe();
        }
    }
}
