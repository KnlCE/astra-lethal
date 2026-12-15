using System.Reflection;
using Astra.Sdk;
using UnityEngine;
using UnityEngine.Events;

namespace AstraLethal
{
    /// <summary>
    /// The ship's own buttons, pressed for you the way you would press them: the hangar door's open and
    /// close buttons and the teleporter's button are the game's <c>InteractTrigger</c>s, found by what
    /// their press calls (<c>HangarShipDoor.PlayDoorAnimation(closed)</c>,
    /// <c>ShipTeleporter.PressTeleportButtonOnLocalClient</c>), and pressed with
    /// <c>InteractTrigger.Interact(your employee)</c>, which keeps every rule the game has for the button
    /// (powered, cooling down, the door's hydraulics).
    /// </summary>
    static class Ship
    {
        static readonly Member<bool> Interactable = Lethal.InteractTrigger.Member<bool>("interactable");
        static readonly Member<UnityEventBase> OnInteract = Lethal.InteractTrigger.Member<UnityEventBase>("onInteract");
        static readonly Member<bool> IsInverseTeleporter = Lethal.ShipTeleporter.Member<bool>("isInverseTeleporter");
        static readonly Member<float> DoorPower = Lethal.HangarShipDoor.Member<float>("doorPower");
        static readonly Member<bool> Overheated = Lethal.HangarShipDoor.Member<bool>("overheated");
        static readonly Member<bool> ButtonsEnabled = Lethal.HangarShipDoor.Member<bool>("buttonsEnabled");
        static readonly Member<Component> TriggerScript = Lethal.HangarShipDoor.Member<Component>("triggerScript");
        static readonly MethodInfo PlayDoorAnimation = Lethal.Method(Lethal.HangarShipDoor, "PlayDoorAnimation", false, typeof(bool));
        static readonly MethodInfo SetDoorsClosedServerRpc = Lethal.Method(Lethal.StartOfRound, "SetDoorsClosedServerRpc", false, typeof(bool));
        static readonly MethodInfo SetShipDoorsClosed = Lethal.Method(Lethal.StartOfRound, "SetShipDoorsClosed", false, typeof(bool));
        static readonly MethodInfo Interact = Lethal.Method(Lethal.InteractTrigger, "Interact", false, typeof(Transform));
        static readonly GameType ManualCameraRenderer = GameType.Find("ManualCameraRenderer");
        static readonly GameType TransformAndName = GameType.Find("TransformAndName");
        static readonly Member<object> MapScreen = Lethal.StartOfRound.Member<object>("mapScreen");
        static readonly Member<object> TargetedPlayer = ManualCameraRenderer.Member<object>("targetedPlayer");
        static readonly Member<System.Collections.IList> RadarTargets = ManualCameraRenderer.Member<System.Collections.IList>("radarTargets");
        static readonly Member<Transform> TargetTransform = TransformAndName.Member<Transform>("transform");
        static readonly MethodInfo SwitchRadarTargetAndSync = Lethal.Method(ManualCameraRenderer, "SwitchRadarTargetAndSync", false, typeof(int));

        static readonly Member<string> HoverTip = Lethal.InteractTrigger.Member<string>("hoverTip");

        /// <summary>The button whose press calls <paramref name="method"/> on a <paramref name="target"/>
        /// object (its persistent listeners) — on <paramref name="only"/> when given, with the bool
        /// argument <paramref name="arg"/> when given — or null.</summary>
        static Component Button(GameType target, string method, Object only = null, bool? arg = null)
        {
            var targetType = target.ClrType;
            if (targetType == null) return null;
            foreach (var o in Lethal.All(Lethal.InteractTrigger))
            {
                var c = o as Component;
                var e = c != null ? OnInteract.Get(c) : null;
                if (e == null) continue;
                for (int i = 0; i < e.GetPersistentEventCount(); i++)
                {
                    var t = e.GetPersistentTarget(i);
                    if (t == null || !targetType.IsInstanceOfType(t) || e.GetPersistentMethodName(i) != method) continue;
                    if (only != null && t != only) continue;
                    if (arg is bool want && !ArgumentIs(e, i, c, want)) continue;
                    return c;
                }
            }
            return null;
        }

        static readonly FieldInfo PersistentCalls = typeof(UnityEventBase).GetField("m_PersistentCalls", BindingFlags.NonPublic | BindingFlags.Instance);

        /// <summary>Whether the <paramref name="index"/>th persistent call of <paramref name="e"/> passes
        /// <paramref name="want"/>: its bool argument (Unity keeps it in <c>m_PersistentCalls</c>, not in
        /// the public API), else the button's hover tip ("Close door" / "Open door").</summary>
        static bool ArgumentIs(UnityEventBase e, int index, Component button, bool want)
        {
            try
            {
                const BindingFlags Own = BindingFlags.NonPublic | BindingFlags.Instance;
                var group = PersistentCalls?.GetValue(e);
                var calls = group?.GetType().GetField("m_Calls", Own)?.GetValue(group) as System.Collections.IList;
                var call = calls != null && index < calls.Count ? calls[index] : null;
                var args = call?.GetType().GetField("m_Arguments", Own)?.GetValue(call);
                if (args?.GetType().GetField("m_BoolArgument", Own)?.GetValue(args) is bool b) return b == want;
            }
            catch (System.Exception) { }
            var tip = (HoverTip.Get(button) ?? "").ToLowerInvariant();
            return tip.Contains(want ? "close" : "open");
        }

        /// <summary>Press <paramref name="button"/> as your employee would. False: no button, it is not
        /// pressable now (cooling down, unpowered), or the game refused.</summary>
        static bool Press(Component button)
        {
            var you = LethalPlayer.Body;
            if (button == null || you == null) return false;
            if (!Interactable.Get(button, true)) return false;
            return Lethal.Call(Interact, button, you);
        }

        /// <summary>For a log: every button whose hover tip says "door", with what each of its events calls.</summary>
        static string DoorButtons()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var o in Lethal.All(Lethal.InteractTrigger))
            {
                var c = o as Component;
                if (c == null) continue;
                var tip = HoverTip.Get(c) ?? "";
                if (tip.IndexOf("door", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                sb.Append($"['{tip.Replace("\n", " ")}' on '{c.name}':");
                foreach (var fi in c.GetType().GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                {
                    if (!(fi.GetValue(c) is UnityEventBase e) || e.GetPersistentEventCount() == 0) continue;
                    sb.Append($" {fi.Name}=");
                    for (int i = 0; i < e.GetPersistentEventCount(); i++)
                    {
                        var t = e.GetPersistentTarget(i);
                        sb.Append($"{(t != null ? t.GetType().Name : "null")}.{e.GetPersistentMethodName(i)};");
                    }
                }
                sb.Append("] ");
            }
            return sb.Length > 0 ? sb.ToString() : "none";
        }

        public enum DoorResult { Done, Already, NotLanded, NoButton, Refused }

        /// <summary>Open or close the hangar door. Its buttons work only on the ground (the game keeps
        /// them for a landed ship), and closed it drains the door's power until it overheats.</summary>
        public static DoorResult Door(bool close)
        {
            if (LethalWorld.Now != LethalWorld.Phase.Landed) return DoorResult.NotLanded;
            if (LethalWorld.HangarClosed == close) return DoorResult.Already;
            // The buttons play the door's animation (PlayDoorAnimation(closed)), which then calls SetDoorClosed
            // or SetDoorOpen (build 22825947); a build whose buttons call those directly is taken too.
            var button = Button(Lethal.HangarShipDoor, close ? "SetDoorClosed" : "SetDoorOpen")
                ?? Button(Lethal.HangarShipDoor, "PlayDoorAnimation", arg: close);
            if (button == null)
            {
                PluginLog.WarnOnce("door button " + close, $"no hangar door button that calls HangarShipDoor.PlayDoorAnimation({(close ? "true" : "false")}) or {(close ? "SetDoorClosed" : "SetDoorOpen")} was found; door buttons here: {DoorButtons()}");
                // Alone (game tools are), the door itself does what its buttons do: its animation, which
                // then shuts or opens it; never while its buttons are off or it is overheated.
                var door = Lethal.First(Lethal.HangarShipDoor) as Component;
                var trigger = door != null ? TriggerScript.Get(door) : null;
                if (door == null) return DoorResult.NoButton;
                // Overheated, or the game holding its buttons (taking off, landing): its buttons do nothing now.
                if (!ButtonsEnabled.Get(door, true) || (trigger != null && !Interactable.Get(trigger, true)))
                    return DoorResult.Refused;
                // What its buttons do: the door's animation, and the round's door state through the round's
                // own call (StartOfRound.SetDoorsClosedServerRpc, which sets hangarDoorsClosed on every copy).
                // The animation alone moved nothing (the sound played, the door stayed open, the power full).
                var round = Lethal.Round;
                Lethal.Call(PlayDoorAnimation, door, close);
                if (round == null || !Lethal.Call(SetDoorsClosedServerRpc, round, close)) return DoorResult.Refused;
                // A host's call to its own server may land a frame later: alone, set it here as the call will.
                if (LethalWorld.HangarClosed != close) Lethal.Call(SetShipDoorsClosed, round, close);
                PluginLog.Info($"door: {(close ? "closing" : "opening")} it as its buttons do (animation + SetDoorsClosedServerRpc): {(LethalWorld.HangarClosed ? "closed" : "open")} now");
                return LethalWorld.HangarClosed == close ? DoorResult.Done : DoorResult.Refused;
            }
            return Press(button) ? DoorResult.Done : DoorResult.Refused;
        }

        /// <summary>The hangar door's power, 0..1 (closed it drains; at 0 it opens by itself).</summary>
        public static float DoorPowerNow
        {
            get
            {
                var door = Lethal.First(Lethal.HangarShipDoor);
                return door != null ? DoorPower.Get(door, 1f) : 1f;
            }
        }

        public static bool DoorOverheated => Lethal.First(Lethal.HangarShipDoor) is Object door && door != null && Overheated.Get(door);

        public enum TeleportResult { Done, NoTeleporter, CoolingDown, NotLanded, Refused }

        /// <summary>
        /// Press the (ordinary, not inverse) teleporter's button: it beams back to the ship the employee the
        /// ship's monitor follows — alone in the game that is you (<c>ShipTeleporter</c>).
        /// </summary>
        public static TeleportResult TeleportYou()
        {
            var p = LethalWorld.Now;
            if (p != LethalWorld.Phase.Landed && p != LethalWorld.Phase.Landing) return TeleportResult.NotLanded;
            Component teleporter = null;
            foreach (var o in Lethal.All(Lethal.ShipTeleporter))
                if (o is Component c && c != null && !IsInverseTeleporter.Get(c)) teleporter = c;
            if (teleporter == null) return TeleportResult.NoTeleporter;
            var button = Button(Lethal.ShipTeleporter, "PressTeleportButtonOnLocalClient", teleporter);
            if (button == null)
            {
                PluginLog.WarnOnce("teleport button", "no teleporter button that calls ShipTeleporter.PressTeleportButtonOnLocalClient was found");
                return TeleportResult.Refused;
            }
            if (!Interactable.Get(button, true)) return TeleportResult.CoolingDown;
            // It beams up the one the ship's monitor shows: a radar booster may be on it now. The monitor
            // turns in a moment (ManualCameraRenderer.updateMapTarget waits a frame or two), so then the
            // press waits for it (Step).
            switch (MonitorOnYou())
            {
                case Monitor.OnYou:
                    return Press(button) ? TeleportResult.Done : TeleportResult.Refused;
                case Monitor.Turning:
                    pendingButton = button;
                    pendingUntil = Time.unscaledTime + PressWithin;
                    return TeleportResult.Done;
                default:
                    return TeleportResult.Refused;
            }
        }

        /// <summary>How long a press waits for the monitor to turn to you, seconds.</summary>
        const float PressWithin = 1.5f;
        static Component pendingButton;
        static float pendingUntil;

        /// <summary>A teleport press still waiting for the monitor is not made (<paramref name="why"/> for the
        /// log).</summary>
        public static void CancelTeleport(string why)
        {
            if (pendingButton == null) return;
            pendingButton = null;
            PluginLog.Info($"the teleport was not pressed: {why}");
        }

        /// <summary>Every frame: a teleport waiting for the monitor presses once it shows you, while she may
        /// still act (<paramref name="acts"/>, alone, landed).</summary>
        public static void Step(bool acts)
        {
            if (pendingButton == null) return;
            var p = LethalWorld.Now;
            if (!acts || !LethalWorld.Alone || (p != LethalWorld.Phase.Landed && p != LethalWorld.Phase.Landing))
            {
                CancelTeleport(!acts ? "she may no longer act" : !LethalWorld.Alone ? "you no longer play alone" : "the ship is not landed");
                return;
            }
            if (Time.unscaledTime > pendingUntil)
            {
                PluginLog.Warn("the teleport was not pressed: the ship's monitor did not turn to you in time");
                pendingButton = null;
                return;
            }
            if (MonitorOnYou(turn: false) != Monitor.OnYou) return;
            var button = pendingButton;
            pendingButton = null;
            if (!Press(button)) PluginLog.Warn("the teleport was not pressed: the game refused the button");
        }

        enum Monitor { OnYou, Turning, Cannot }

        /// <summary>Turn the ship's monitor to your employee (as its switch button does), if it shows
        /// anyone or anything else.</summary>
        static Monitor MonitorOnYou(bool turn = true)
        {
            var r = Lethal.Round;
            var you = LethalPlayer.Local;
            var body = LethalPlayer.Body;
            var screen = r != null ? MapScreen.Get(r) : null;
            if (screen == null || you == null || body == null) return Monitor.Cannot;
            if (ReferenceEquals(TargetedPlayer.Get(screen), you)) return Monitor.OnYou;
            if (!turn) return Monitor.Turning;
            var targets = RadarTargets.Get(screen);
            if (targets == null) return Monitor.Cannot;
            for (int i = 0; i < targets.Count; i++)
                if (targets[i] != null && TargetTransform.Get(targets[i]) == body)
                    return Lethal.Call(SwitchRadarTargetAndSync, screen, i) ? Monitor.Turning : Monitor.Cannot;
            return Monitor.Cannot;
        }

        public static void Probe()
        {
            _ = Interactable.Exists && OnInteract.Exists && IsInverseTeleporter.Exists && DoorPower.Exists && Overheated.Exists;
        }
    }
}
