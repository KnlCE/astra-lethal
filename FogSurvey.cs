using System;
using System.Collections;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// For the log, once per moon and side of the facility's doors: the haze this level is built with —
    /// every Volume whose profile has HDRP's Fog (its weight, whether it is global, the fog's own numbers)
    /// and the Local Volumetric Fog boxes (how many, the densest few). The games coordinator asked for it
    /// (2026-12-13) to see what the foundation's fog reading meets in Lethal Company's dark. By reflection:
    /// this plugin does not compile against HDRP.
    /// </summary>
    static class FogSurvey
    {
        static readonly Type VolumeType = Type.GetType("UnityEngine.Rendering.Volume, Unity.RenderPipelines.Core.Runtime");
        static readonly Type LocalFogType = Type.GetType("UnityEngine.Rendering.HighDefinition.LocalVolumetricFog, Unity.RenderPipelines.HighDefinition.Runtime");
        static string surveyed = "", pending = "";
        static float at;

        /// <summary>Once a frame: a new moon or side is surveyed 3 s after you get there (the facility
        /// and the weather's boxes appear a moment after the landing).</summary>
        public static void Step()
        {
            if (LethalWorld.Now != LethalWorld.Phase.Landed) return;
            string key = LethalWorld.Moon + (LethalPlayer.Inside ? " inside" : " outside");
            if (key == surveyed) return;
            if (key != pending)
            {
                pending = key;
                at = Time.time + 3f;
                return;
            }
            if (Time.time < at) return;
            surveyed = key;
            try { PluginLog.Info($"fog here ({key}): {Volumes()}; {LocalFogs()}"); }
            catch (Exception e) { PluginLog.WarnOnce("fog survey", $"fog survey failed: {e.GetType().Name}: {e.Message}"); }
        }

        static string Volumes()
        {
            if (VolumeType == null) return "no Volume type";
            var sb = new StringBuilder();
            int volumes = 0;
            foreach (var o in UnityEngine.Object.FindObjectsOfType(VolumeType))
            {
                volumes++;
                var v = o as Behaviour;
                var profile = Get(o, "sharedProfile");
                if (!(Get(profile, "components") is IEnumerable components)) continue;
                foreach (var c in components)
                {
                    if (c == null || c.GetType().Name != "Fog") continue;
                    if (sb.Length > 0) sb.Append(" | ");
                    sb.Append($"'{v?.name}' {(Get(o, "isGlobal") is true ? "global" : "local")} weight {Get(o, "weight")} priority {Get(o, "priority")}{(v != null && !v.isActiveAndEnabled ? " (off)" : "")}: ")
                      .Append($"active {Get(c, "active")}, enabled {Param(c, "enabled")}, meanFreePath {Param(c, "meanFreePath")}, albedo {Param(c, "albedo")}, baseHeight {Param(c, "baseHeight")}, maxFog {Param(c, "maximumHeight")}, volumetric {Param(c, "enableVolumetricFog")}");
                }
            }
            return $"{volumes} Volume(s){(sb.Length > 0 ? ", with Fog: " + sb : ", none with Fog")}";
        }

        static string LocalFogs()
        {
            if (LocalFogType == null) return "no LocalVolumetricFog type";
            var all = UnityEngine.Object.FindObjectsOfType(LocalFogType);
            var cam = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            var list = new System.Collections.Generic.List<(float mfp, string text)>();
            foreach (var o in all)
            {
                var b = o as Behaviour;
                var p = Get(o, "parameters");
                float mfp = Get(p, "meanFreePath") is float m ? m : float.PositiveInfinity;
                var size = Get(p, "size") is Vector3 s ? s : Vector3.zero;
                var pos = b != null ? b.transform.position : Vector3.zero;
                list.Add((mfp, $"'{b?.name}' mfp {mfp:0.##} albedo {Get(p, "albedo")} size {size} at {pos} ({Vector3.Distance(pos, cam):0} m from the camera){(b != null && !b.isActiveAndEnabled ? " (off)" : "")}"));
            }
            list.Sort((x, y) => x.mfp.CompareTo(y.mfp));
            var sb = new StringBuilder($"{all.Length} LocalVolumetricFog box(es)");
            for (int i = 0; i < list.Count && i < 4; i++) sb.Append(i == 0 ? ", densest: " : " | ").Append(list[i].text);
            return sb.ToString();
        }

        /// <summary>A volume parameter's value (and "(not overridden)" when its override is off).</summary>
        static string Param(object component, string name)
        {
            var p = Get(component, name);
            if (p == null) return "-";
            var value = Get(p, "value");
            return Get(p, "overrideState") is false ? $"{value} (not overridden)" : $"{value}";
        }

        static object Get(object o, string name)
        {
            if (o == null) return null;
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            for (var t = o.GetType(); t != null; t = t.BaseType)
            {
                var prop = t.GetProperty(name, Any | BindingFlags.DeclaredOnly);
                if (prop != null && prop.GetIndexParameters().Length == 0) return prop.GetValue(o);
                var field = t.GetField(name, Any | BindingFlags.DeclaredOnly);
                if (field != null) return field.GetValue(o);
            }
            return null;
        }
    }
}
