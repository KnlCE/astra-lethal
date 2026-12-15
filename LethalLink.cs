using System.Collections.Generic;
using Astra.Bridge;
using Astra.Sdk;
using BepInEx.Logging;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// Lethal Company through Astra Link (AstraPlugins <c>spec/games/link-v1.md</c>): what her AI may do
    /// here, and what it is told. The table that declares all of it is <c>[integration.link]</c> in
    /// <c>astra-gi.toml</c>, with its schemas in <c>astra/</c>; this class answers it.
    /// <para><b>Off unless Astra turns it on.</b> The foundation connects only when Astra started the game
    /// with a link file for this integration, and Astra grants only what you switched on for the game.</para>
    /// <para><b>What changes your game, only when you ask, and only alone.</b> The <c>danger = "game"</c>
    /// tools (the hangar door, the teleporter, the facility's doors and turrets) press the game's own
    /// buttons for you. Astra offers them only in a turn YOU started, with "She may act in the game" on
    /// (link-v1.md §5, "Actions in the game"), and this game refuses them anywhere but a game you host
    /// alone (<see cref="Game"/>). Everything told to the AI is facts — names from the schemas' enums,
    /// numbers, booleans — never text from the game or from another player.</para>
    /// </summary>
    sealed class LethalLink
    {
        /// <summary>A hit that takes at least this many points of your 100 is an event.</summary>
        const int HurtPoints = 20;
        /// <summary>Between two <c>player_hurt</c> events at least this long, seconds.</summary>
        const float HurtEvery = 5f;
        /// <summary>The context is looked at this often, and sent only when it changed, seconds.</summary>
        const float ContextEvery = 1f;

        enum State { Out, Alive, Dead }

        readonly GameLink link;
        readonly Orders orders;
        readonly Carry carry;
        readonly Guide guide;
        readonly ManualLogSource log;

        State state = State.Out;
        int highHealth = -1;
        float highHealthAt, lastHurt = -100;
        float nextContext;
        string lastContext;
        bool startPending;
        /// <summary>The quota this game was last seen at, and whether it was met then: a quota met while
        /// you play is the goal reached.</summary>
        int quotaSeen = -1;
        bool quotaMetSeen;

        public LethalLink(GameIntegration astra, Orders orders, Carry carry, Guide guide, ManualLogSource log)
        {
            link = astra.Link;
            this.orders = orders;
            this.carry = carry;
            this.guide = guide;
            this.log = log;
            link.Tool("move", a => Her(() => Move(a.Str("to"))))
                .Tool("guide", a => Her(() => GuideTo(a.Str("to"))))
                .Tool("get_status", _ => InGame(Status))
                .Tool("scrap_report", a => InGame(() => ScrapReport(a.Str("scope"))))
                .Tool("threats_nearby", _ => InGame(ThreatsNearby))
                .Tool("quota_plan", _ => InGame(QuotaPlan))
                .Tool("ship_door", a => Game(() => ShipDoor(a.Str("state"))))
                .Tool("teleport_me", _ => Game(TeleportMe))
                .Tool("facility", a => Game(() => FacilityAct(a.Str("action"), a.Str("range"))))
                .Tool("buy", a => Game(() => Buy(a.Str("item"), a.Num("count"))))
                .Tool("carry_to_ship", a => Game(() => Drawn(() => CarryToShip(a.Str("what")))))
                .Tool("sell", a => Game(() => Drawn(() => Sell(a.Str("what")))))
                .Tool("bring", a => Game(() => Drawn(() => Bring(a.Str("item")))))
                .Tool("stop_work", _ => StopWork("asked"))
                .OnFrame(Step);
            link.StopWork += why => StopWork(why);
            // How her carrying ended, when you did not stop it yourself (link-v1.md §5 "work_ended").
            carry.Ended += (why, progress) =>
            {
                log.LogInfo($"Astra Link for Lethal Company: carrying ended ({why}, {progress} in the ship)");
                link.Event("work_ended", new LinkData().Set("reason", why).Set("progress", progress));
            };
            // How her leading you ended, when you did not stop it yourself.
            guide.Ended += why =>
            {
                log.LogInfo($"Astra Link for Lethal Company: leading you ended ({why})");
                link.Event("work_ended", new LinkData().Set("reason", why));
            };
            orders.Allowed = () => link.Live && link.Grants.HasTool("move");
            link.GrantsChanged += g =>
            {
                if (!g.HasTool("move")) orders.Reset();
                if (!g.HasTool("guide")) guide.Abort("stopped");
            };
            link.Ended += why =>
            {
                orders.Reset();
                // Nothing watches her work once the session is over (the link's pump stops at its end): it
                // ends with it, and so does a teleport press still waiting for the ship's monitor.
                guide.Abort("stopped", tell: false);
                carry.Abort("stopped", tell: false);
                Ship.CancelTeleport("the session ended");
                log.LogInfo($"Astra Link for Lethal Company ended ({why})");
            };
        }

        /// <summary>The game is closing: say the session ended, if anything still carries it.</summary>
        public void Quit()
        {
            if (state != State.Out) link.Event("session_ended");
            state = State.Out;
        }

        // ---- who may do what --------------------------------------------------------------------------

        /// <summary>A tool that moves her: only while you play and she is drawn.</summary>
        static LinkResult Her(System.Func<LinkResult> act)
        {
            var refused = Playing();
            if (refused != null) return refused;
            if (!AstraSdk.Drawn) return LinkResult.Refuse(LinkRefusal.NotHolding);
            return act();
        }

        /// <summary>Only while she is drawn: her brain, which walks her, runs only then.</summary>
        static LinkResult Drawn(System.Func<LinkResult> act) =>
            AstraSdk.Drawn ? act() : LinkResult.Refuse(LinkRefusal.NotHolding);

        /// <summary>A tool that reads the game: only while you are in a game (dead or alive: a dead
        /// employee still watches the round).</summary>
        static LinkResult InGame(System.Func<LinkResult> act) =>
            LethalWorld.InGame ? act() : LinkResult.Refuse(LinkRefusal.NotInWorld);

        /// <summary>
        /// A <c>danger = "game"</c> tool: it changes your own game. Only while you play, alone in a game you
        /// host (link-v1.md §5, "Actions in the game": Astra checks this too, and the game holds the line
        /// itself), with "She may act in the game" granted.
        /// </summary>
        LinkResult Game(System.Func<LinkResult> act)
        {
            var refused = Playing();
            if (refused != null) return refused;
            if (!LethalWorld.Alone) return LinkResult.Refuse(LinkRefusal.NotAlone);
            if (!link.Acts) return LinkResult.Refuse(LinkRefusal.Busy);
            return act();
        }

        /// <summary>Null while you play; else the refusal that says why not.</summary>
        static LinkResult Playing()
        {
            if (!LethalWorld.InGame) return LinkResult.Refuse(LinkRefusal.NotInWorld);
            if (LethalPlayer.Dead) return LinkResult.Refuse(LinkRefusal.PlayerDead);
            return null;
        }

        // ---- her ----------------------------------------------------------------------------------------

        /// <summary><c>move</c>: follow you, wait where she stands, or walk up to you.</summary>
        LinkResult Move(string to)
        {
            if (to != "follow" && to != "stay" && to != "come") return LinkResult.Refuse(LinkRefusal.BadArgs);
            var player = LethalPlayer.Locate();
            if (player == null) return LinkResult.Refuse(LinkRefusal.Busy);
            var d = new LinkData().Set("doing", to);
            // Told where to be, she leaves what she carries or where she led you (you asked: no work_ended).
            carry.Abort("stopped", tell: false);
            guide.Abort("stopped", tell: false);
            switch (to)
            {
                case "follow":
                    orders.Follow();
                    break;
                case "stay":
                    orders.Stay();
                    break;
                default:
                    orders.Come();
                    d.Set("distance_m", Round1(Flat(player.Value.Feet - orders.HerPosition)));
                    break;
            }
            return LinkResult.Done(d);
        }

        /// <summary><c>guide</c>: she leads you out of the facility, to its main entrance or a fire exit, or
        /// to the ship, walking ahead and waiting for you. What she carries she leaves (you asked).</summary>
        LinkResult GuideTo(string to)
        {
            Guide.Where w;
            switch (to)
            {
                case "exit": w = Guide.Where.Exit; break;
                case "main_entrance": w = Guide.Where.MainEntrance; break;
                case "fire_exit": w = Guide.Where.FireExit; break;
                case "ship": w = Guide.Where.Ship; break;
                default: return LinkResult.Refuse(LinkRefusal.BadArgs);
            }
            if (!orders.HerPlaced) return LinkResult.Refuse(LinkRefusal.Busy);
            guide.Abort("stopped", tell: false);
            switch (guide.Start(w, orders.HerPosition, out float metres, out bool throughDoor))
            {
                case Guide.Refusal.None:
                    carry.Abort("stopped", tell: false);
                    orders.Follow();
                    return LinkResult.Done(new LinkData().Set("to", to).Set("distance_m", Mathf.Round(metres)).Set("through_door", throughDoor));
                case Guide.Refusal.Busy: return LinkResult.Refuse(LinkRefusal.Busy);
                case Guide.Refusal.NotHere: return LinkResult.Refuse(LinkRefusal.UnknownTarget);
                default: return LinkResult.Refuse(LinkRefusal.Failed);
            }
        }

        /// <summary>End all of her work for you, said back as what she was doing. Asked (the stops tool):
        /// its result says it. Any other reason (a lost permission, the session's end): work_ended says it.</summary>
        LinkResult StopWork(string why)
        {
            string was = Job(carry, guide) is var j && j != "idle" ? j : "nothing";
            if (guide.Active)
            {
                guide.Abort("stopped", tell: why != "asked");
                log.LogInfo($"Astra Link for Lethal Company: her leading you stopped ({why})");
            }
            if (carry.Active)
            {
                carry.Abort("stopped", tell: why != "asked");
                log.LogInfo($"Astra Link for Lethal Company: her work stopped ({why})");
            }
            Ship.CancelTeleport($"her work stopped ({why})");
            return LinkResult.Done(new LinkData().Set("stopped", true).Set("was", was));
        }

        /// <summary><c>carry_to_ship</c>: the piece you hold, the nearest one, or every piece near you,
        /// one at a time into the ship.</summary>
        LinkResult CarryToShip(string what)
        {
            Carry.What w;
            switch (what)
            {
                case "from_me": w = Carry.What.FromYou; break;
                case "nearest": w = Carry.What.Nearest; break;
                case "all_near": w = Carry.What.AllNear; break;
                default: return LinkResult.Refuse(LinkRefusal.BadArgs);
            }
            // Not drawn (hidden with the key): she starts nowhere; nothing changes for a refused call.
            if (!orders.HerPlaced) return LinkResult.Refuse(LinkRefusal.Busy);
            switch (carry.Start(w, orders.HerPosition, out int count, out int value))
            {
                case Carry.Refusal.None:
                    orders.Follow();
                    guide.Abort("stopped", tell: false);
                    PluginLog.Info($"Astra Link for Lethal Company: carrying {count} piece(s) worth {value} to the ship ({what})");
                    return LinkResult.Done(new LinkData().Set("count", count).Set("value", value));
                case Carry.Refusal.Busy: return LinkResult.Refuse(LinkRefusal.Busy);
                case Carry.Refusal.NotLanded: return LinkResult.Refuse(LinkRefusal.UnknownTarget);
                case Carry.Refusal.NothingThere: return LinkResult.Refuse(LinkRefusal.UnknownTarget);
                default: return LinkResult.Refuse(LinkRefusal.Failed);
            }
        }

        /// <summary><c>sell</c>: at the Company, she puts the ship's scrap on its counter, one piece at a
        /// time: what <c>quota_plan</c> chooses, or all of it.</summary>
        LinkResult Sell(string what)
        {
            List<Scrap.Piece> pieces;
            switch (what)
            {
                case "quota_plan":
                    var plan = Quota.Make();
                    pieces = plan.Met ? new List<Scrap.Piece>() : plan.Pieces;
                    break;
                case "all":
                    pieces = new List<Scrap.Piece>();
                    foreach (var p in Scrap.All)
                        if (Scrap.InShipToSell(p)) pieces.Add(p);
                    break;
                default: return LinkResult.Refuse(LinkRefusal.BadArgs);
            }
            if (!orders.HerPlaced) return LinkResult.Refuse(LinkRefusal.Busy);
            switch (carry.Sell(pieces, orders.HerPosition, out int count, out int value))
            {
                case Carry.Refusal.None:
                    orders.Follow();
                    guide.Abort("stopped", tell: false);
                    PluginLog.Info($"Astra Link for Lethal Company: selling {count} piece(s) worth {value} ({what})");
                    return LinkResult.Done(new LinkData().Set("count", count).Set("value", value)
                        .Set("pays", Quota.Pays(value, LethalWorld.BuyingRate)));
                case Carry.Refusal.Busy: return LinkResult.Refuse(LinkRefusal.Busy);
                case Carry.Refusal.NotLanded: return LinkResult.Refuse(LinkRefusal.UnknownTarget);
                case Carry.Refusal.NothingThere: return LinkResult.Refuse(LinkRefusal.UnknownTarget);
                case Carry.Refusal.Full: return LinkResult.Refuse(LinkRefusal.LimitReached);
                default: return LinkResult.Refuse(LinkRefusal.Failed);
            }
        }

        /// <summary><c>bring</c>: a piece of the crew's equipment of that kind lying in the ship, to you.</summary>
        LinkResult Bring(string word)
        {
            if (System.Array.IndexOf(Store.Words, word) < 0) return LinkResult.Refuse(LinkRefusal.BadArgs);
            Component item = null;
            foreach (var p in Scrap.All)
                if (!p.IsScrap && p.InShip && p.Loose && p.Body != null && Store.WordOf(p.Name) == word)
                {
                    item = p.Body;
                    break;
                }
            // None of it in the ship: the crew has none, or someone carries it.
            if (item == null) return LinkResult.Refuse(LinkRefusal.NoTool);
            var you = LethalPlayer.Body;
            if (!orders.HerPlaced) return LinkResult.Refuse(LinkRefusal.Busy);
            switch (carry.Bring(item, orders.HerPosition))
            {
                case Carry.Refusal.None:
                    orders.Follow();
                    guide.Abort("stopped", tell: false);
                    int far = you != null ? Mathf.RoundToInt(Vector3.Distance(item.transform.position, you.position)) : 0;
                    PluginLog.Info($"Astra Link for Lethal Company: bringing '{item.name}' ({far} m)");
                    return LinkResult.Done(new LinkData().Set("distance", far));
                case Carry.Refusal.Busy: return LinkResult.Refuse(LinkRefusal.Busy);
                case Carry.Refusal.NotLanded: return LinkResult.Refuse(LinkRefusal.UnknownTarget);
                case Carry.Refusal.NothingThere: return LinkResult.Refuse(LinkRefusal.UnknownTarget);
                default: return LinkResult.Refuse(LinkRefusal.Failed);
            }
        }

        /// <summary>The context's <c>job</c>.</summary>
        static string Job(Carry carry, Guide guide) => guide.Active ? "guiding"
            : !carry.Active ? "idle"
            : carry.Going == Carry.To.Counter ? "selling"
            : carry.Going == Carry.To.You ? "bringing"
            : "carrying";

        // ---- reading the game ---------------------------------------------------------------------------

        static LinkResult Status()
        {
            var d = new LinkData()
                .Set("moon", LethalWorld.Moon)
                .Set("weather", LethalWorld.Weather)
                .Set("health", LethalPlayer.Health)
                .Set("carried_lb", LethalPlayer.CarriedPounds)
                .Set("buying_rate_pct", Mathf.Clamp(Mathf.RoundToInt(LethalWorld.BuyingRate * 100f), 0, 1000));
            int credits = LethalWorld.Credits;
            if (credits >= 0) d.Set("credits", credits);
            float clock = LethalWorld.ClockHours;
            if (!float.IsNaN(clock)) d.Set("clock_hour", Round1(clock));
            LethalWorld.UntilLeaving(out _, out float minutes);
            if (!float.IsNaN(minutes)) d.Set("real_minutes_left", Round1(minutes));
            return LinkResult.Done(d);
        }

        static LinkResult ScrapReport(string scope)
        {
            scope = string.IsNullOrEmpty(scope) ? "near" : scope;
            if (scope != "near" && scope != "level") return LinkResult.Refuse(LinkRefusal.BadArgs);
            var body = LethalPlayer.Body;
            if (body == null) return LinkResult.Refuse(LinkRefusal.Busy);
            var you = body.position;
            bool inside = LethalPlayer.Inside;
            int count = 0, value = 0;
            Scrap.Piece nearest = default;
            float best = float.PositiveInfinity;
            foreach (var p in Scrap.All)
            {
                if (!Scrap.Lying(p)) continue;
                if (scope == "near" && !Scrap.Near(p, you, inside)) continue;
                count++;
                value += p.Value;
                // The nearest: on your side of the facility's doors first (the other side is far by any path).
                float d = Vector3.Distance(p.Position, you) + (p.InFactory == inside ? 0 : 100000f);
                if (d < best)
                {
                    best = d;
                    nearest = p;
                }
            }
            var data = new LinkData().Set("scope", scope).Set("count", count).Set("total_value", value);
            if (count > 0 && nearest.Body != null)
            {
                data.Set("nearest_value", nearest.Value)
                    .Set("nearest_m", Round1(Vector3.Distance(nearest.Position, you)))
                    .Set("nearest_dir", Direction(body, nearest.Position))
                    .Set("nearest_height", Height(you, nearest.Position))
                    .Set("nearest_two_handed", nearest.TwoHanded);
            }
            return LinkResult.Done(data);
        }

        static LinkResult ThreatsNearby()
        {
            var body = LethalPlayer.Body;
            if (body == null) return LinkResult.Refuse(LinkRefusal.Busy);
            bool inside = LethalPlayer.Inside;
            var near = Threats.Near(body.position, inside);
            var data = new LinkData().Set("count", near.Count).Set("where", inside ? "inside" : "outside");
            if (near.Count > 0)
                data.Set("nearest", near.Nearest)
                    .Set("nearest_m", Round1(near.NearestMetres))
                    .Set("nearest_dir", Direction(body, near.NearestPosition))
                    .Set("nearest_height", Height(body.position, near.NearestPosition));
            return LinkResult.Done(data);
        }

        static LinkResult QuotaPlan()
        {
            var plan = Quota.Make();
            return LinkResult.Done(new LinkData()
                .Set("quota_left", LethalWorld.QuotaLeft)
                .Set("met", plan.Met)
                .Set("enough", plan.Enough)
                .Set("sell_count", plan.Count)
                .Set("sell_value", plan.Value)
                .Set("pays", plan.Pays)
                .Set("over", plan.Over)
                .Set("ship_value", plan.ShipValue));
        }

        // ---- the ship's buttons, the facility's codes -----------------------------------------------

        static LinkResult ShipDoor(string want)
        {
            if (want != "open" && want != "close") return LinkResult.Refuse(LinkRefusal.BadArgs);
            bool close = want == "close";
            bool was = LethalWorld.HangarClosed;
            var done = Ship.Door(close);
            switch (done)
            {
                case Ship.DoorResult.Done:
                case Ship.DoorResult.Already:
                    break;
                case Ship.DoorResult.NotLanded:
                case Ship.DoorResult.NoButton:
                    return LinkResult.Refuse(LinkRefusal.UnknownTarget);
                default:
                    // The button would not press: the door overheated, or the game holds its buttons.
                    return LinkResult.Refuse(LinkRefusal.Busy);
            }
            // Pressed: the game sets the door's state a little later, so what was asked is what it is now.
            bool closed = done == Ship.DoorResult.Done ? close : LethalWorld.HangarClosed;
            return LinkResult.Done(new LinkData()
                .Set("door", closed ? "closed" : "open")
                .Set("changed", closed != was)
                .Set("power_pct", Mathf.Clamp(Mathf.RoundToInt(Ship.DoorPowerNow * 100f), 0, 100)));
        }

        static LinkResult TeleportMe()
        {
            switch (Ship.TeleportYou())
            {
                case Ship.TeleportResult.Done: return LinkResult.Done(new LinkData().Set("teleporting", true));
                case Ship.TeleportResult.NoTeleporter: return LinkResult.Refuse(LinkRefusal.NoTool);
                case Ship.TeleportResult.CoolingDown: return LinkResult.Refuse(LinkRefusal.Busy);
                case Ship.TeleportResult.NotLanded: return LinkResult.Refuse(LinkRefusal.UnknownTarget);
                default: return LinkResult.Refuse(LinkRefusal.Failed);
            }
        }

        static LinkResult FacilityAct(string action, string range)
        {
            range = string.IsNullOrEmpty(range) ? "near" : range;
            if (range != "near" && range != "all") return LinkResult.Refuse(LinkRefusal.BadArgs);
            if (LethalWorld.Now != LethalWorld.Phase.Landed || LethalWorld.AtCompany) return LinkResult.Refuse(LinkRefusal.UnknownTarget);
            var body = LethalPlayer.Body;
            if (body == null) return LinkResult.Refuse(LinkRefusal.Busy);
            var outcome = Facility.Act(action, range == "all", body.position);
            if (outcome == null) return LinkResult.Refuse(LinkRefusal.BadArgs);
            var o = outcome.Value;
            if (o.Found == 0) return LinkResult.Refuse(LinkRefusal.UnknownTarget);
            PluginLog.Info($"Astra Link for Lethal Company: {action} ({range}): {o.Done} of {o.Found}, {o.Skipped} skipped");
            return LinkResult.Done(new LinkData().Set("found", o.Found).Set("done", o.Done).Set("skipped", o.Skipped));
        }

        // ---- the terminal's store ------------------------------------------------------------------------

        static LinkResult Buy(string item, double? count)
        {
            int n = count.HasValue ? (int)System.Math.Round(count.Value) : 1;
            if (n < 1 || n > Store.DropshipHold || System.Array.IndexOf(Store.Words, item) < 0) return LinkResult.Refuse(LinkRefusal.BadArgs);
            var o = Store.Buy(item, n);
            string outcome;
            switch (o.Outcome)
            {
                case Store.Outcome.Bought: outcome = "bought"; break;
                case Store.Outcome.NotEnoughCredits: outcome = "not_enough_credits"; break;
                case Store.Outcome.DropshipFull: outcome = "dropship_full"; break;
                case Store.Outcome.VehicleOnWay: outcome = "vehicle_on_way"; break;
                case Store.Outcome.NotSold: return LinkResult.Refuse(LinkRefusal.UnknownTarget);
                case Store.Outcome.NoTerminal: return LinkResult.Refuse(LinkRefusal.NotInWorld);
                case Store.Outcome.Busy: return LinkResult.Refuse(LinkRefusal.Busy);
                default: return LinkResult.Refuse(LinkRefusal.Failed);
            }
            if (o.Outcome == Store.Outcome.Bought)
                PluginLog.Info($"Astra Link for Lethal Company: bought {n} {item} for {o.Cost}, {o.CreditsLeft} credits left");
            return LinkResult.Done(new LinkData()
                .Set("outcome", outcome)
                .Set("count", n)
                .Set("cost", o.Cost)
                .Set("percent_off", o.PercentOff)
                .Set("credits_left", o.CreditsLeft)
                .Set("arrives", o.Soon ? "this_landing" : "next_landing"));
        }

        // ---- what happens: events, the context, quiet --------------------------------------------------

        /// <summary>Every frame while Link is connected, whether she is drawn or not.</summary>
        float landedAt = -1;

        void Step()
        {
            bool game = LethalWorld.InGame;
            bool dead = game && LethalPlayer.Dead;
            link.Alone(game && LethalWorld.Alone);
            Ship.Step(link.Live && link.Acts);
            carry.Watch(link.Live && link.Acts);
            guide.Watch(link.Live);
            // Once per moon, a while after landing (the facility's mesh is baked by then): where the mesh is.
            if (LethalWorld.Now == LethalWorld.Phase.Landed && !LethalWorld.AtCompany)
            {
                if (landedAt < 0) landedAt = Time.time;
                else if (Time.time - landedAt > 5f) Carry.Survey();
            }
            else landedAt = -1;

            if (!game)
            {
                if (state != State.Out && !startPending) link.Event("session_ended");
                state = State.Out;
                startPending = false;
            }
            else if (!dead)
            {
                if (state == State.Out) Begin();
                else if (state == State.Dead)
                {
                    link.Event("player_revived");
                    highHealth = -1;
                }
                state = State.Alive;
            }
            else if (state == State.Alive)
            {
                link.Event("player_died");
                state = State.Dead;
            }
            if (startPending && state != State.Out && link.Live)
            {
                link.Event("session_started");
                startPending = false;
            }

            // Quiet: not in the main menu, nor while you type at the terminal or in the chat.
            link.Quiet(state == State.Out || LethalPlayer.Busy);
            if (state == State.Out) return;
            try
            {
                if (state == State.Alive) Hurt();
                QuotaMet();
                if (Time.unscaledTime >= nextContext)
                {
                    nextContext = Time.unscaledTime + ContextEvery;
                    SayContext();
                }
            }
            catch (System.Exception e)
            {
                // What the game is told may miss a frame; the session, quiet and "alone" above must not.
                if (warnedStep.Add(e.GetType().FullName + e.TargetSite)) log.LogWarning($"Astra Link for Lethal Company: telling Astra what happens failed this frame: {e}");
            }
        }

        readonly HashSet<string> warnedStep = new HashSet<string>();

        /// <summary>Into a game: a session starts, she follows.</summary>
        void Begin()
        {
            orders.Reset();
            lastContext = null;
            highHealth = -1;
            quotaSeen = -1;
            nextContext = Time.unscaledTime + 2f;
            startPending = true;
        }

        /// <summary>A hit that took <see cref="HurtPoints"/> or more of your health within half a second.</summary>
        void Hurt()
        {
            int h = LethalPlayer.Health;
            float now = Time.time;
            // The highest health of the last half second: a hit that lands over a few frames counts whole.
            if (highHealth < 0 || h >= highHealth || now - highHealthAt > 0.5f)
            {
                highHealth = h;
                highHealthAt = now;
            }
            int lost = highHealth - h;
            if (lost < HurtPoints || now - lastHurt < HurtEvery) return;
            lastHurt = now;
            highHealth = h;
            highHealthAt = now;
            link.Event("player_hurt", new LinkData().Set("damage", lost).Set("health", h));
        }

        /// <summary>The quota met while you play: the goal reached (once per quota).</summary>
        void QuotaMet()
        {
            int quota = LethalWorld.ProfitQuotaNow;
            if (quota <= 0) return;
            bool met = LethalWorld.QuotaFulfilledNow >= quota;
            if (quota != quotaSeen)
            {
                quotaSeen = quota;
                quotaMetSeen = met;
                return;
            }
            if (met && !quotaMetSeen) link.Event("goal_reached", new LinkData().Set("goal", "quota_met"));
            quotaMetSeen = met;
        }

        /// <summary>What the game is like now (the <c>context</c> schema), sent when it changed.</summary>
        void SayContext()
        {
            string phase = LethalWorld.PhaseWord, place = Place();
            LethalWorld.UntilLeaving(out float hours, out _);
            // Half hours: the AI needs "about two hours left", and a finer clock would resend every second.
            double hoursLeft = float.IsNaN(hours) ? -1 : System.Math.Round(hours * 2) / 2;
            int quotaLeft = LethalWorld.QuotaLeft, daysLeft = LethalWorld.DaysLeft;
            int shipScrap = 0;
            foreach (var p in Scrap.All)
                if (Scrap.InShipToSell(p)) shipScrap += p.Value;
            var body = LethalPlayer.Body;
            int danger = body != null && !LethalPlayer.Dead ? Threats.Near(body.position, LethalPlayer.Inside).Count : 0;
            string job = Job(carry, guide);
            string key = $"{phase}|{hoursLeft}|{quotaLeft}|{daysLeft}|{shipScrap}|{place}|{danger}|{job}";
            if (key == lastContext) return;
            var d = new LinkData()
                .Set("phase", phase)
                .Set("quota_left", quotaLeft)
                .Set("days_left", daysLeft)
                .Set("ship_scrap", shipScrap)
                .Set("place", place)
                .Set("danger_near", danger)
                .Set("job", job);
            if (hoursLeft >= 0) d.Set("hours_left", hoursLeft);
            if (link.Context(d)) lastContext = key;
        }

        static string Place()
        {
            if (LethalWorld.Now == LethalWorld.Phase.Orbit) return "orbit";
            if (LethalPlayer.InShip) return "ship";
            return LethalPlayer.Inside ? "facility" : "outside";
        }

        // ---- words for where things are -----------------------------------------------------------------

        /// <summary>Where <paramref name="at"/> is from you: ahead, right, behind or left of where you face.</summary>
        internal static string Direction(Transform you, Vector3 at)
        {
            var to = at - you.position;
            to.y = 0;
            if (to.sqrMagnitude < 0.25f) return "ahead";
            var fwd = you.forward;
            fwd.y = 0;
            float angle = Vector3.SignedAngle(fwd, to, Vector3.up);
            if (angle >= -45 && angle <= 45) return "ahead";
            if (angle > 45 && angle < 135) return "right";
            if (angle < -45 && angle > -135) return "left";
            return "behind";
        }

        /// <summary>Above or below you by more than a storey, or about level.</summary>
        internal static string Height(Vector3 you, Vector3 at)
        {
            float dy = at.y - you.y;
            return dy > 2.5f ? "above" : dy < -2.5f ? "below" : "same";
        }

        static double Round1(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0 : System.Math.Round(v, 1);

        static float Flat(Vector3 v) => new Vector3(v.x, 0, v.z).magnitude;
    }
}
