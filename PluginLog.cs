using System.Collections.Generic;
using BepInEx.Logging;

namespace AstraLethal
{
    /// <summary>What this plugin writes in BepInEx's log from where it has no plugin logger at hand.</summary>
    static class PluginLog
    {
        static readonly ManualLogSource log = Logger.CreateLogSource("Astra for Lethal Company");
        static readonly HashSet<string> warned = new HashSet<string>();

        public static void Info(string text) => log.LogInfo(text);

        public static void Warn(string text) => log.LogWarning(text);

        /// <summary>A warning said once per <paramref name="key"/>: what fails every frame is logged once.</summary>
        public static void WarnOnce(string key, string text)
        {
            lock (warned)
            {
                if (!warned.Add(key)) return;
            }
            log.LogWarning(text);
        }
    }
}
