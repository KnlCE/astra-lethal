using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Astra.Sdk;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// The terminal's store, worked as the host's own terminal works it (Terminal.LoadNewNodeIfAffordable
    /// on the server): the price is the item's worth at today's sale, the credits go down, the order goes
    /// into the dropship's list and every client is told. The dropship brings it some 40 s after the ship
    /// lands on a moon (ItemDropship), as an order typed at the terminal.
    /// </summary>
    static class Store
    {
        /// <summary>The store's items her AI may name, by the game's own <c>itemName</c> (letters only,
        /// lower case). The survival kit (a bundle, not an item of the list) and vehicles are left out.</summary>
        static readonly (string game, string word)[] Goods =
        {
            ("walkietalkie", "walkie_talkie"),
            ("flashlight", "flashlight"),
            ("proflashlight", "pro_flashlight"),
            ("shovel", "shovel"),
            ("lockpicker", "lockpicker"),
            ("stungrenade", "stun_grenade"),
            ("boombox", "boombox"),
            ("tzpinhalant", "tzp_inhalant"),
            ("zapgun", "zap_gun"),
            ("jetpack", "jetpack"),
            ("extensionladder", "extension_ladder"),
            ("radarbooster", "radar_booster"),
            ("spraypaint", "spray_paint"),
            ("weedkiller", "weed_killer"),
            ("beltbag", "belt_bag"),
        };

        /// <summary>The words <c>buy</c>'s <c>item</c> enum holds (tools/check-link.py keeps them equal).</summary>
        public static readonly string[] Words =
        {
            "walkie_talkie", "flashlight", "pro_flashlight", "shovel", "lockpicker", "stun_grenade", "boombox",
            "tzp_inhalant", "zap_gun", "jetpack", "extension_ladder", "radar_booster", "spray_paint",
            "weed_killer", "belt_bag",
        };

        /// <summary>The dropship's hold, as the terminal counts it.</summary>
        public const int DropshipHold = 12;

        static readonly Member<object> BuyableItemsList = Lethal.Terminal.Member<object>("buyableItemsList");
        static readonly Member<object> ItemSalesPercentages = Lethal.Terminal.Member<object>("itemSalesPercentages");
        static readonly Member<object> OrderedItemsFromTerminal = Lethal.Terminal.Member<object>("orderedItemsFromTerminal");
        static readonly Member<int> NumberOfItemsInDropship = Lethal.Terminal.Member<int>("numberOfItemsInDropship");
        static readonly Member<bool> VehicleInDropship = Lethal.Terminal.Member<bool>("vehicleInDropship");
        static readonly Member<int> GroupCredits = Lethal.Terminal.Member<int>("groupCredits");
        static readonly Member<bool> UseCreditsCooldown = Lethal.Terminal.Member<bool>("useCreditsCooldown");
        static readonly Member<string> ItemName = Lethal.Item.Member<string>("itemName");
        static readonly Member<int> CreditsWorth = Lethal.Item.Member<int>("creditsWorth");
        static readonly GameType ItemDropship = GameType.Find("ItemDropship");

        static readonly FieldInfo GroupCreditsField = Lethal.Field(Lethal.Terminal, "groupCredits");
        static readonly FieldInfo NumberOfItemsInDropshipField = Lethal.Field(Lethal.Terminal, "numberOfItemsInDropship");
        static readonly MethodInfo SyncGroupCreditsClientRpc = Lethal.Method(Lethal.Terminal, "SyncGroupCreditsClientRpc", false, typeof(int), typeof(int));

        public enum Outcome { Bought, NotEnoughCredits, DropshipFull, VehicleOnWay, NotSold, NoTerminal, Busy, Failed }

        public struct Order
        {
            public Outcome Outcome;
            public int Count;
            /// <summary>What it costs (or would cost) at today's sale.</summary>
            public int Cost;
            public int CreditsLeft;
            /// <summary>Its sale today, percent off (0: full price).</summary>
            public int PercentOff;
            /// <summary>The dropship brings it on this landing (it is on a moon now), not after the next one.</summary>
            public bool Soon;
        }

        public static void Probe()
        {
            _ = BuyableItemsList.Exists && ItemSalesPercentages.Exists && OrderedItemsFromTerminal.Exists
                && NumberOfItemsInDropship.Exists && VehicleInDropship.Exists && GroupCredits.Exists
                && ItemName.Exists && CreditsWorth.Exists && ItemDropship.Exists;
        }

        /// <summary>The word of an item by its game <c>itemName</c>, or null: not one of the store's goods.</summary>
        public static string WordOf(string itemName)
        {
            var l = Letters(itemName);
            foreach (var g in Goods)
                if (g.game == l) return g.word;
            return null;
        }

        static string Letters(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var chars = new List<char>(name.Length);
            foreach (char c in name)
                if (char.IsLetter(c)) chars.Add(char.ToLowerInvariant(c));
            return new string(chars.ToArray());
        }

        /// <summary>The store's index of the item her AI named, or -1.</summary>
        static int IndexOf(IList items, string word)
        {
            string game = null;
            foreach (var g in Goods)
                if (g.word == word) game = g.game;
            if (game == null || items == null) return -1;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it is UnityEngine.Object u && u == null) continue;
                if (it != null && Letters(ItemName.Get(it)) == game) return i;
            }
            PluginLog.WarnOnce("store " + word, $"the store has no item called '{game}' (this game build names it otherwise)");
            return -1;
        }

        /// <summary>Order <paramref name="count"/> of <paramref name="word"/>, paid from the crew's credits.
        /// The host's own terminal path: only the host may change the list and the credits.</summary>
        public static Order Buy(string word, int count)
        {
            var o = new Order { Count = count };
            var term = Lethal.First(Lethal.Terminal);
            if (term == null) { o.Outcome = Outcome.NoTerminal; return o; }
            var items = BuyableItemsList.Get(term) as IList;
            int index = IndexOf(items, word);
            if (index < 0) { o.Outcome = Outcome.NotSold; return o; }

            int pct = 100;
            if (ItemSalesPercentages.Get(term) is IList sales && index < sales.Count)
            {
                try { pct = Convert.ToInt32(sales[index]); }
                catch { pct = 100; }
            }
            int worth = CreditsWorth.Get(items[index], 0);
            o.Cost = (int)(worth * (pct / 100f) * count);
            o.PercentOff = Mathf.Clamp(100 - pct, 0, 100);
            int credits = GroupCredits.Get(term, 0);
            int onWay = NumberOfItemsInDropship.Get(term, 0);
            o.CreditsLeft = credits;
            o.Soon = SoonOnThisLanding();

            // The terminal waits for a credits sync (a route to a moon, a ship upgrade): it would overwrite ours.
            if (UseCreditsCooldown.Get(term)) { o.Outcome = Outcome.Busy; return o; }
            if (VehicleInDropship.Get(term)) { o.Outcome = Outcome.VehicleOnWay; return o; }
            if (count + onWay > DropshipHold) { o.Outcome = Outcome.DropshipFull; return o; }
            if (credits < o.Cost) { o.Outcome = Outcome.NotEnoughCredits; return o; }

            if (!(OrderedItemsFromTerminal.Get(term) is IList<int> ordered) || GroupCreditsField == null
                || NumberOfItemsInDropshipField == null || SyncGroupCreditsClientRpc == null)
            {
                o.Outcome = Outcome.Failed;
                return o;
            }
            int left = Mathf.Clamp(credits - o.Cost, 0, 10000000);
            int hold = onWay + count;
            if (!Lethal.Set(GroupCreditsField, term, left)) { o.Outcome = Outcome.Failed; return o; }
            for (int i = 0; i < count; i++) ordered.Add(index);
            Lethal.Set(NumberOfItemsInDropshipField, term, hold);
            // The server's path tells every client the credits and the hold (and itself: a host runs its
            // own client RPC too).
            Lethal.Call(SyncGroupCreditsClientRpc, term, left, hold);
            o.CreditsLeft = left;
            o.Outcome = Outcome.Bought;
            return o;
        }

        /// <summary>The dropship flies on this landing: the ship is on a moon that has one.</summary>
        static bool SoonOnThisLanding() =>
            LethalWorld.Now == LethalWorld.Phase.Landed && Lethal.First(ItemDropship) != null;
    }
}
