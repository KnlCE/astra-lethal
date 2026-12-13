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
        static readonly Type FogType = Type.GetType("UnityEngine.Rendering.HighDefinition.Fog, Unity.RenderPipelines.HighDefinition.Runtime");
        static readonly Type HDCameraType = Type.GetType("UnityEngine.Rendering.HighDefinition.HDCamera, Unity.RenderPipelines.HighDefinition.Runtime");
        static readonly Type VolumeManagerType = Type.GetType("UnityEngine.Rendering.VolumeManager, Unity.RenderPipelines.Core.Runtime");
        static string surveyed = "", pending = "", lastLine = "";
        static float at, nextLine;

        /// <summary>Once a frame: a new moon or side is surveyed 3 s after you get there (the facility
        /// and the weather's boxes appear a moment after the landing).</summary>
        public static void Step(Astra.Sdk.FrameContext f)
        {
            if (LethalWorld.Now != LethalWorld.Phase.Landed) return;
            if (Time.time >= nextLine && f.Camera != null && f.Her.Placed)
            {
                nextLine = Time.time + 10f;
                try
                {
                    var line = ToHer(f.Camera, f.Her.Position + Vector3.up);
                    if (line != lastLine) PluginLog.Info("fog to her: " + line);
                    lastLine = line;
                }
                catch (Exception e) { PluginLog.WarnOnce("fog to her", $"fog to her failed: {e.GetType().Name}: {e.Message}"); }
            }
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
            try { PluginLog.Info($"fog here ({key}): {Volumes()}; {LocalFogs()}; picture: {Picture(f.Camera)}"); }
            catch (Exception e) { PluginLog.WarnOnce("fog survey", $"fog survey failed: {e.GetType().Name}: {e.Message}"); }
        }

        static readonly string[] Grading = { "Tonemapping", "Exposure", "ColorAdjustments", "WhiteBalance", "LiftGammaGain", "ShadowsMidtonesHighlights", "SplitToning", "ChannelMixer", "ColorCurves", "Bloom", "MotionBlur" };
        static readonly Type ParameterType = Type.GetType("UnityEngine.Rendering.VolumeParameter, Unity.RenderPipelines.Core.Runtime");

        /// <summary>What the camera's own volume stack does to the picture after the fog: the tonemapper
        /// and every grading it sets (each overridden parameter). Her picture is laid over the game's
        /// AFTER all of it, so her fog's colour has to be compared with the game's through it.</summary>
        static string Picture(Camera cam)
        {
            object hd = null;
            try { hd = HDCameraType?.GetMethod("GetOrCreate", new[] { typeof(Camera), typeof(int) })?.Invoke(null, new object[] { cam, 0 }); }
            catch { }
            var stack = Get(hd, "volumeStack");
            if (stack == null || ParameterType == null) return "no camera stack";
            var get = stack.GetType().GetMethod("GetComponent", new[] { typeof(Type) });
            var sb = new StringBuilder();
            foreach (var name in Grading)
            {
                var type = Type.GetType($"UnityEngine.Rendering.HighDefinition.{name}, Unity.RenderPipelines.HighDefinition.Runtime");
                var c = type != null ? get?.Invoke(stack, new object[] { type }) : null;
                if (c == null) continue;
                var set = new StringBuilder();
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (!ParameterType.IsAssignableFrom(field.FieldType)) continue;
                    var p = field.GetValue(c);
                    if (p == null || (Get(p, "overrideState") is false && !(name == "Tonemapping" && field.Name == "mode"))) continue;
                    var v = Get(p, "value");
                    if (v is UnityEngine.Object || v is AnimationCurve || (v != null && v.GetType().Name.Contains("Curve"))) continue;
                    set.Append(set.Length > 0 ? ", " : "").Append(field.Name).Append(' ').Append(v is float x ? x.ToString("0.###") : $"{v}");
                }
                if (set.Length > 0) sb.Append(sb.Length > 0 ? " | " : "").Append(name).Append(": ").Append(set);
            }
            // The camera's anti-aliasing: TAA reprojects the frame with motion vectors her picture never
            // writes, so whether she can be drawn before the game's post-processing depends on it.
            Component data = null;
            foreach (var c in cam.GetComponents<Component>())
                if (c != null && c.GetType().Name == "HDAdditionalCameraData") { data = c; break; }
            sb.Append(sb.Length > 0 ? " | " : "").Append($"camera anti-aliasing {(data != null ? $"{Get(data, "antialiasing")}" : "none (no HDAdditionalCameraData)")}");
            // Where the foundation draws her in HDRP's render (its custom pass volume's injection point).
            var passType = Type.GetType("UnityEngine.Rendering.HighDefinition.CustomPassVolume, Unity.RenderPipelines.HighDefinition.Runtime");
            string at = "no pass";
            if (passType != null)
                foreach (var o in Resources.FindObjectsOfTypeAll(passType))
                    if (o is Component v && v.gameObject.name == "Astra (HDRP pass)") at = $"{Get(o, "injectionPoint")}";
            sb.Append($" | her pass at {at}");
            return sb.ToString();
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

        /// <summary>
        /// Every 10 s, when it changed: how much of her the game's fog leaves between the camera and her
        /// chest, and what the foundation reads instead (the games coordinator, 2026-12-13). The Fog of
        /// the shared volume stack (VolumeManager.instance.stack, what the foundation reads) and of the
        /// camera's own stack (HDCamera.volumeStack, what HDRP renders with); the height fog's optical
        /// depth along the way, as HDRP computes it (extinction 1/meanFreePath, falling off above
        /// baseHeight with a scale height of 0.144765 × (maximumHeight − baseHeight)); each Local
        /// Volumetric Fog box the way crosses (metres inside ÷ its meanFreePath; its fades are not
        /// counted); and the share of her that shows through.
        /// </summary>
        static string ToHer(Camera cam, Vector3 chest)
        {
            var from = cam.transform.position;
            float d = Vector3.Distance(from, chest);
            var shared = StackFog(VolumeManagerType != null ? Get(VolumeManagerType.GetProperty("instance")?.GetValue(null), "stack") : null);
            object hd = null;
            try { hd = HDCameraType?.GetMethod("GetOrCreate", new[] { typeof(Camera), typeof(int) })?.Invoke(null, new object[] { cam, 0 }); }
            catch { }
            var own = StackFog(Get(hd, "volumeStack"));

            float tauGlobal = own != null ? HeightDepth(own, from, chest) : 0f;
            var sb = new StringBuilder($"{d:0.0} m; shared stack: {Describe(shared)}; the camera's stack: {Describe(own)}; boxes on the way:");
            float tauBoxes = 0f;
            int crossed = 0;
            string inBox = null;
            float inBoxMfp = float.PositiveInfinity;
            if (LocalFogType != null)
                foreach (var o in UnityEngine.Object.FindObjectsOfType(LocalFogType))
                {
                    if (!(o is Behaviour b) || !b.isActiveAndEnabled) continue;
                    var p = Get(o, "parameters");
                    float mfp = Get(p, "meanFreePath") is float m ? m : float.PositiveInfinity;
                    var size = Get(p, "size") is Vector3 s ? s : Vector3.zero;
                    var inv = Quaternion.Inverse(b.transform.rotation);
                    var a = inv * (from - b.transform.position);
                    var z = inv * (chest - b.transform.position);
                    if (Inside(a, size) && mfp < inBoxMfp) { inBox = b.name; inBoxMfp = mfp; }
                    float len = Through(a, z, size * 0.5f);
                    if (len <= 0.01f) continue;
                    tauBoxes += len / Mathf.Max(mfp, 0.01f);
                    crossed++;
                    sb.Append($" '{b.name}' {len:0.0} m in, mfp {mfp:0.##}, albedo {Get(p, "albedo")}, fade +{Get(p, "positiveFade")} -{Get(p, "negativeFade")}, by distance {Get(p, "distanceFadeStart")}..{Get(p, "distanceFadeEnd")}, {Get(p, "blendingMode")};");
                }
            if (crossed == 0) sb.Append(" none;");
            // What the foundation sends today: the shared stack's fog, or the densest box the camera is in.
            float readMfp = shared != null && shared.On ? shared.Mfp : float.PositiveInfinity;
            if (inBoxMfp < readMfp) readMfp = inBoxMfp;
            float sent = float.IsInfinity(readMfp) ? 0f : d / Mathf.Max(readMfp, 0.01f);
            sb.Append($" optical depth: height fog {tauGlobal:0.###} + boxes {tauBoxes:0.###} -> she shows {100 * Mathf.Exp(-(tauGlobal + tauBoxes)):0}%;")
              .Append($" the foundation reads mfp {(float.IsInfinity(readMfp) ? "none" : readMfp.ToString("0.##"))}{(inBox != null ? $" (the camera is in '{inBox}')" : "")} -> she shows {100 * Mathf.Exp(-sent):0}%");
            return sb.ToString();
        }

        sealed class FogNow
        {
            public bool On, Volumetric;
            public float Mfp, Base, Max, MaxDistance, Anisotropy, Dimmer, DepthExtent;
            public string Mode, Color, Tint, Albedo;
        }

        static FogNow StackFog(object stack)
        {
            if (stack == null || FogType == null) return null;
            var fog = stack.GetType().GetMethod("GetComponent", new[] { typeof(Type) })?.Invoke(stack, new object[] { FogType });
            if (fog == null) return null;
            float F(string n) => Get(Get(fog, n), "value") is float v ? v : float.NaN;
            return new FogNow
            {
                On = Get(fog, "active") is true && Get(Get(fog, "enabled"), "value") is true,
                Volumetric = Get(Get(fog, "enableVolumetricFog"), "value") is true,
                Mfp = F("meanFreePath"), Base = F("baseHeight"), Max = F("maximumHeight"), MaxDistance = F("maxFogDistance"),
                Anisotropy = F("anisotropy"), Dimmer = F("globalLightProbeDimmer"), DepthExtent = F("depthExtent"),
                Mode = $"{Get(Get(fog, "colorMode"), "value")}", Color = $"{Get(Get(fog, "color"), "value")}",
                Tint = $"{Get(Get(fog, "tint"), "value")}", Albedo = $"{Get(Get(fog, "albedo"), "value")}",
            };
        }

        static string Describe(FogNow g) => g == null ? "none"
            : $"{(g.On ? "on" : "off")} mfp {g.Mfp:0.##}, height {g.Base:0.#}..{g.Max:0.#}, colour {g.Mode} {(g.Mode == "ConstantColor" ? g.Color : "tint " + g.Tint)}, albedo {g.Albedo}, volumetric {g.Volumetric} (anisotropy {g.Anisotropy:0.##}, probe dimmer {g.Dimmer:0.##}, depth extent {g.DepthExtent:0.#}), max distance {g.MaxDistance:0}";

        /// <summary>HDRP's height fog between two points: extinction 1/meanFreePath at and below
        /// baseHeight, falling as exp(−(y − baseHeight) / H) above it, H = 0.144765 × the layer's depth.</summary>
        static float HeightDepth(FogNow g, Vector3 a, Vector3 b)
        {
            if (!g.On || !(g.Mfp > 0)) return 0f;
            float h = 0.144765f * Mathf.Max(0.01f, g.Max - g.Base);
            float len = Mathf.Min(Vector3.Distance(a, b), g.MaxDistance > 0 ? g.MaxDistance : float.MaxValue);
            const int Steps = 32;
            float sum = 0f;
            for (int i = 0; i < Steps; i++)
            {
                float y = Mathf.Lerp(a.y, b.y, (i + 0.5f) / Steps);
                sum += Mathf.Exp(-Mathf.Max(0f, y - g.Base) / h);
            }
            return sum / Steps * len / g.Mfp;
        }

        static bool Inside(Vector3 local, Vector3 size) =>
            Mathf.Abs(local.x) <= size.x * 0.5f && Mathf.Abs(local.y) <= size.y * 0.5f && Mathf.Abs(local.z) <= size.z * 0.5f;

        /// <summary>The length of the segment a→b (box-local) inside the box of half extents <paramref name="half"/>.</summary>
        static float Through(Vector3 a, Vector3 b, Vector3 half)
        {
            var dir = b - a;
            float t0 = 0f, t1 = 1f;
            for (int k = 0; k < 3; k++)
            {
                if (Mathf.Abs(dir[k]) < 1e-6f)
                {
                    if (Mathf.Abs(a[k]) > half[k]) return 0f;
                    continue;
                }
                float u = (-half[k] - a[k]) / dir[k], v = (half[k] - a[k]) / dir[k];
                if (u > v) { var w = u; u = v; v = w; }
                t0 = Mathf.Max(t0, u);
                t1 = Mathf.Min(t1, v);
                if (t0 >= t1) return 0f;
            }
            return (t1 - t0) * dir.magnitude;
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
