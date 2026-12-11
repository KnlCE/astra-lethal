using System.Collections.Generic;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// What to sell at the Company to meet the quota: the smallest overshoot. The desk pays
    /// <c>(int)(sum of scrap values × today's buying rate)</c> for everything on it at once
    /// (<c>DepositItemsDesk.SellItemsOnServer</c>), so the plan is the subset of the ship's scrap whose
    /// value sum S is the least with <c>(int)(S × rate) ≥ what is left</c>. A subset sum over the
    /// values, which are small integers (a few hundred at most each).
    /// </summary>
    static class Quota
    {
        /// <summary>More than this many pieces, or sums past this, and the plan is greedy instead (it
        /// stays a plan, just not the least overshoot).</summary>
        const int MostPieces = 400, MostSum = 60000;

        public struct Plan
        {
            /// <summary>The quota is met already, or nothing is left to sell for it.</summary>
            public bool Met;
            /// <summary>The ship's scrap covers what is left.</summary>
            public bool Enough;
            /// <summary>The planned pieces' value sum, before the rate.</summary>
            public int Value;
            /// <summary>What the desk would pay for them.</summary>
            public int Pays;
            public int Count;
            /// <summary>Paid beyond what is left.</summary>
            public int Over;
            /// <summary>The ship's scrap in all, before the rate.</summary>
            public int ShipValue;
            public List<Scrap.Piece> Pieces;
        }

        public static int Pays(int value, float rate) => (int)(value * rate);

        public static Plan Make()
        {
            float rate = LethalWorld.BuyingRate;
            int need = LethalWorld.QuotaLeft;
            var ship = new List<Scrap.Piece>();
            int shipValue = 0;
            foreach (var p in Scrap.All)
                if (Scrap.InShipToSell(p))
                {
                    ship.Add(p);
                    shipValue += p.Value;
                }
            var plan = new Plan { ShipValue = shipValue, Pieces = new List<Scrap.Piece>() };
            if (need <= 0)
            {
                plan.Met = true;
                plan.Enough = true;
                return plan;
            }
            if (rate <= 0 || Pays(shipValue, rate) < need)
            {
                // Not enough: the plan is everything (what selling it all would pay).
                plan.Pieces.AddRange(ship);
                plan.Value = shipValue;
                plan.Pays = Pays(shipValue, rate);
                plan.Count = ship.Count;
                return plan;
            }
            plan.Enough = true;
            var chosen = ship.Count <= MostPieces && shipValue <= MostSum ? Least(ship, need, rate) : Greedy(ship, need, rate);
            foreach (int i in chosen)
            {
                plan.Pieces.Add(ship[i]);
                plan.Value += ship[i].Value;
            }
            plan.Count = plan.Pieces.Count;
            plan.Pays = Pays(plan.Value, rate);
            plan.Over = Mathf.Max(0, plan.Pays - need);
            return plan;
        }

        /// <summary>The subset with the least value sum S such that (int)(S × rate) ≥ need.</summary>
        static List<int> Least(List<Scrap.Piece> ship, int need, float rate)
        {
            int total = 0;
            foreach (var p in ship) total += p.Value;
            // from[s] = the piece that first reached sum s (-1: not reached), with prev[s] its sum before.
            var from = new int[total + 1];
            var prev = new int[total + 1];
            for (int s = 1; s <= total; s++) from[s] = -1;
            from[0] = -2;
            for (int i = 0; i < ship.Count; i++)
            {
                int v = ship[i].Value;
                for (int s = total; s >= v; s--)
                    if (from[s] == -1 && from[s - v] != -1)
                    {
                        from[s] = i;
                        prev[s] = s - v;
                    }
            }
            for (int s = 0; s <= total; s++)
            {
                if (from[s] == -1 || Pays(s, rate) < need) continue;
                var picked = new List<int>();
                for (int at = s; at > 0; at = prev[at]) picked.Add(from[at]);
                return picked;
            }
            return Greedy(ship, need, rate);
        }

        /// <summary>The biggest pieces first until it pays, then any piece that is not needed dropped.</summary>
        static List<int> Greedy(List<Scrap.Piece> ship, int need, float rate)
        {
            var order = new List<int>();
            for (int i = 0; i < ship.Count; i++) order.Add(i);
            order.Sort((a, b) => ship[b].Value.CompareTo(ship[a].Value));
            var picked = new List<int>();
            int sum = 0;
            foreach (int i in order)
            {
                if (Pays(sum, rate) >= need) break;
                picked.Add(i);
                sum += ship[i].Value;
            }
            for (int k = picked.Count - 1; k >= 0; k--)
                if (Pays(sum - ship[picked[k]].Value, rate) >= need)
                {
                    sum -= ship[picked[k]].Value;
                    picked.RemoveAt(k);
                }
            return picked;
        }
    }
}
