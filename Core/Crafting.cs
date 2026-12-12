using System;
using System.Globalization;
using System.Linq;

namespace ProbablyAccountant
{
    // A stock unit can supply several uses. A pool's cost follows the number
    // of uses remaining across all its units. Only discarded units leave stock.
    internal sealed class UseShare
    {
        internal readonly Part Stock;
        internal readonly int Available, Used, Exhausted;
        internal UseShare(Part stock, int available, int used, int exhausted)
        {
            Stock = stock;
            Available = available;
            Used = used;
            Exhausted = exhausted;
        }

        internal string Detail => Stock.Key + " ×" + Used.ToString(CultureInfo.InvariantCulture)
            + "/" + Available.ToString(CultureInfo.InvariantCulture);
    }

    internal sealed partial class Book
    {
        static decimal TakeUses(Draft d, UseShare share)
        {
            var p = share.Stock;
            var lot = d.Get(p.Key);
            if (lot == null || lot.Qty != p.Qty || lot.Type != p.Type || lot.Account != p.Account
                || (p.Account != A.Raw && p.Account != A.Goods)
                || share.Available < p.Qty || share.Used <= 0 || share.Used > share.Available
                || share.Exhausted < 0 || share.Exhausted > Math.Min(p.Qty, share.Used)
                || share.Available - share.Used < p.Qty - share.Exhausted
                || (share.Used == share.Available) != (share.Exhausted == p.Qty))
            {
                d.E.Missing = true;
                return 0;
            }

            decimal Share(decimal amount) => share.Used == share.Available ? amount :
                Math.Min(amount, Round(amount * share.Used / share.Available));
            decimal cost = Share(lot.Cost);
            decimal reserve = Math.Max(cost - lot.Net, Math.Min(cost, Share(lot.Reserve)));
            d.E.Estimated |= lot.EstimatedBasis(reserve);
            lot.Shell = null;
            lot.Qty -= share.Exhausted;
            lot.Cost -= cost;
            lot.Reserve -= reserve;
            d.E.Missing |= lot.Missing;
            d.Pair(A.Wip, p.Account, cost - reserve, Flow.None, p.Key);
            return cost - reserve;
        }

        internal const string RecipeMaterials = "recipe.start/material/";

        // Start vouchers share a single batch. The draw happened before the
        // battery was destroyed, so it takes its weighted average share first.
        internal bool RecipeInputs(string job, Part[] materials, Part[] draws)
        {
            string inputId = RecipeMaterials + job, meterId = "power.batch/" + job;
            if (ids.Contains(inputId) || ids.Contains(meterId) || Lots.ContainsKey(job)) return false;
            if (materials.Any(p => p.Key == job) || draws.Any(p => p.Key == job || p.Account != A.Energy))
                throw new ArgumentException("Invalid recipe inputs");
            if (draws.Length == 0 || materials.Length == 0)
            {
                if (draws.Length != 0) Start(meterId, job, draws);
                else if (materials.Length != 0) Start(inputId, job, materials);
                return true;
            }
            var meter = new Draft(this, meterId, Kind.Start, job + " ← " + Detail(draws));
            var feed = new Draft(meter, inputId, job + " ← " + Detail(materials));
            decimal cost = 0;
            foreach (var part in draws) cost += meter.Take(part, A.Wip, out _);
            foreach (var part in materials) cost += feed.Take(part, A.Wip, out _);
            var work = feed.Add(new Part(job, job, 1, 1, A.Wip), cost);
            work.Estimated |= meter.E.Estimated;
            work.Missing |= meter.E.Missing;
            feed.Commit();
            return true;
        }

        // Post the whole feed as one draft so a rejected batch cannot leave a
        // partially charged tool behind. The usual Start path has no shares.
        internal void CraftStart(string id, string job, Part[] inputs, UseShare[] shares, bool partial)
        {
            string detail = Detail(inputs);
            if (shares.Length != 0)
            {
                if (inputs.Length != 0) detail += " · ";
                detail += string.Join(" · ", shares.Select(s => s.Detail));
            }
            Record(id, Kind.Start, job + " ← " + detail, d =>
            {
                d.E.Missing = partial;
                decimal cost = 0;
                foreach (var p in inputs)
                {
                    if (p.Key == job) throw new ArgumentException("Batch cannot consume itself");
                    cost += d.Take(p, A.Wip, out _);
                }
                foreach (var share in shares)
                {
                    if (share.Stock.Key == job || inputs.Any(p => p.Key == share.Stock.Key)
                        || shares.Count(s => s.Stock.Key == share.Stock.Key) != 1)
                        throw new ArgumentException("Overlapping use-count stock");
                    cost += TakeUses(d, share);
                }
                var lot = d.Get(job);
                if (lot == null) d.Add(new Part(job, job, 1, 1, A.Wip), cost);
                else
                {
                    if (lot.Account != A.Wip) throw new ArgumentException("Not WIP");
                    lot.Cost += cost;
                    lot.Estimated |= d.E.Estimated;
                    lot.Missing |= d.E.Missing;
                }
            });
        }
    }
}
