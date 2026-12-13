using Astra.Sdk;
using BepInEx;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// Astra for Lethal Company: she comes along on the job.
    /// <list type="bullet">
    /// <item>she accompanies YOUR employee and is composited into the camera you look through (the
    /// game's active camera: yours, or the spectator's), pixelated with the rest of the game;</item>
    /// <item>she is sized to your employee's standing height, walks the game's own walls and floors
    /// (its colliders-and-rooms mask), and follows you in and out of the facility;</item>
    /// <item>raw facts for her animation set every frame — how frightened you are, whether you are
    /// inside the facility or in the ship, crouching, on a ladder, under water. What they look like is
    /// the set's business (a pack can make her scared, quiet, or curious);</item>
    /// <item>with Astra Link (when Astra started the game with it, and only what you switched on), her AI
    /// may ask her to wait, come or follow; read the round for you (the clock, the quota, the loot and
    /// the creatures near you, what to sell for the quota); and, when you ask in a game you host alone,
    /// press the ship's buttons for you — the hangar door, the teleporter — and work the facility's
    /// secure doors, turrets and mines with their terminal codes (<see cref="LethalLink"/>).</item>
    /// </list>
    /// Every game type (<c>StartOfRound</c>, <c>GameNetworkManager</c>, <c>PlayerControllerB</c>) is
    /// reached by NAME through <see cref="Astra.Sdk.GameType"/>: this plugin compiles against the
    /// Astra SDK, BepInEx and Unity only — never the game's own assemblies.
    /// </summary>
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInDependency(AstraSdk.Guid, AstraSdk.Dependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        static readonly GameType StartOfRoundType = GameType.Find("StartOfRound");
        static readonly Member<Camera> ActiveCamera = StartOfRoundType.Member<Camera>("activeCamera");
        static readonly Member<int> CollidersAndRoomMaskAndDefault =
            StartOfRoundType.Member<int>("collidersAndRoomMaskAndDefault");
        static readonly Member<float> FearLevel = StartOfRoundType.Member<float>("fearLevel");

        LethalLink lethalLink;

        void Awake()
        {
            var astra = AstraSdk.Register(MyPluginInfo.PLUGIN_GUID, "Lethal Company");
            astra.Defaults.MatchPlayerHeight = 0.95f;
            astra.Defaults.TeleportDistance = 25f;
            astra.UseCamera(() => ActiveCamera.Get(StartOfRoundType.Static<object>("Instance")));
            astra.UsePlayer(_ => LethalPlayer.Locate());
            // Its dark is darker than most games': at the engine's default floor she read as a lit
            // figure in a pitch-black corridor (live check 2026-10-07), and at a floor of 0.10 still as a
            // figure you see clearly where you see nothing else (live check 2026-12-13). Nearly none.
            astra.UseLook(floor: 0.05f); // the engine's lowest: it bounds the floor to 0.05
            // The player's night vision lights the walls, not her. IgnoreLights is the foundation's from
            // 0.11.1: found by name until this integration builds against it.
            var ignoreLights = typeof(GameIntegration).GetMethod("IgnoreLights", new[] { typeof(System.Func<Light, bool>) });
            if (ignoreLights != null) ignoreLights.Invoke(astra, new object[] { (System.Func<Light, bool>)LethalPlayer.IsNightVision });
            else Logger.LogInfo("this Astra foundation cannot leave a light out (IgnoreLights, 0.11.1): the player's night vision lights her too");
            var orders = new Orders();
            var carry = new Carry(astra, Config);
            astra.UseBrain(new LethalBrain(orders, carry));
            // The way across the moon and the building: the foundation's follower walks round fences and
            // walls on the game's NavMesh instead of straight at you (live check 2026-12-12: she walked
            // into a fence and through the air toward the ship).
            astra.UsePathHint(PathHints.NavMesh);
            lethalLink = new LethalLink(astra, orders, carry, Logger);
            astra.OnFrame(f =>
            {
                var round = StartOfRoundType.Static<object>("Instance");
                if (round != null)
                {
                    // The game's own walls-and-floors mask, once the round exists.
                    int mask = CollidersAndRoomMaskAndDefault.Get(round);
                    Sight.Walls = mask;
                    astra.Defaults.GroundMask = mask | Floors.Extra(LethalPlayer.Body, mask);
                    f.Params.Set("fear", FearLevel.Get(round));
                }
                var p = LethalPlayer.Local;
                if (p == null) return;
                FogSurvey.Step(f);
                f.Params.Set("inside", LethalPlayer.IsInsideFactory.Get(p))
                    .Set("in_ship", LethalPlayer.IsInHangarShipRoom.Get(p))
                    .Set("crouching", LethalPlayer.IsCrouching.Get(p))
                    .Set("ladder", LethalPlayer.IsClimbingLadder.Get(p))
                    .Set("underwater", LethalPlayer.IsUnderwater.Get(p))
                    .Set("carrying", carry.Holding);
            });
            Logger.LogInfo("Astra is coming along on the job");
        }

        bool probed;

        void Update()
        {
            // Every name this plugin reads, looked up once in the first round, so a name this build of the
            // game lacks is in the log (not first met by a tool call in the middle of a job).
            if (probed || Lethal.Round == null) return;
            probed = true;
            Lethal.Probe();
            var missing = new System.Collections.Generic.List<string>(GameType.Missing);
            missing.AddRange(Lethal.MissingMethods);
            if (missing.Count > 0) Logger.LogWarning("names this Lethal Company build lacks (what needs them will not work): " + string.Join(", ", missing));
        }

        void OnApplicationQuit() => lethalLink?.Quit();
    }
}
