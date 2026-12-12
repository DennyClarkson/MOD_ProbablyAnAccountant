using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        // Only count liquid added since a proven empty state. A bottle bought
        // with contents has a combined price and needs a BASE split instead.
        decimal? ContentsCost(string key, int before)
        {
            decimal change = 0;
            bool ration = false, released = false;
            foreach (int i in PreviousMentions(key, before))
            {
                var e = Journal[i];
                bool Is(string code) => e.Id.StartsWith(code, StringComparison.Ordinal);
                if (e.Kind == Kind.Impairment)
                {
                    // A later sale or harvest shows the released net only.
                    if (released) return null;
                    continue;
                }
                if (e.Missing) return null;
                if (e.Kind == Kind.Move && Is("liquid.tap/"))
                {
                    if (Is("liquid.tap/fill#")) return change;
                    continue;
                }
                if (e.Kind == Kind.Move && Is("liquid.move/") && e.InternalCost.HasValue)
                {
                    // A transfer memo reports net only. Reconstruct no gross
                    // component from it when a reserve moved with the goods.
                    if (Is("liquid.move/reserved/")) return null;
                    if (e.Item.EndsWith(" → " + key, StringComparison.Ordinal))
                    {
                        change += e.InternalCost.Value;
                        if (Is("liquid.move/fill/")) return change;
                    }
                    else if (Is("liquid.move/fill/empty#") || Is("liquid.move/mix/empty#")) return change;
                    else change -= e.InternalCost.Value;
                    continue;
                }
                if (e.Kind == Kind.Move && Is("wine.water#") && e.Item.EndsWith(" → " + key, StringComparison.Ordinal))
                {
                    var amount = TransferCost(i);
                    if (!amount.HasValue) return null;
                    change += amount.Value;
                    ration = true;
                    continue;
                }
                if (e.Kind == Kind.Use && (Is("liquid.drain#") || Is("wine.discard#") || Is("personal.drink#")))
                    return change;
                if ((e.Kind == Kind.Use && Is("fountain.cost#")) || (e.Kind == Kind.Start && Is("harvest.start#")))
                {
                    released = true;
                    change += e.Lines.Where(l => l.Item == key).Sum(l => l.Delta(A.Goods));
                    continue;
                }
                if (ration && (e.Kind == Kind.Buy || e.Kind == Kind.Gift || e.Kind == Kind.Opening)) return change;
                break;
            }
            return null;
        }

        internal decimal? LiquidShare(string key, decimal liquid, decimal total, out bool estimated)
        {
            estimated = false;
            if (!Lots.TryGetValue(key, out var lot) || lot.Qty != 1 || lot.Missing) return null;
            if (lot.Cost == 0) return 0;
            decimal? amount = ContentsCost(key, Journal.Count);
            if (amount.HasValue && amount >= 0 && amount <= lot.Cost) return amount / lot.Cost;
            estimated = true;
            return liquid > 0 && liquid < total ? liquid / total : (decimal?)null;
        }

        bool Vessel(Part p) => p != null && p.Account == A.Goods && p.Qty == 1
            && p.Key.StartsWith("item/", StringComparison.Ordinal)
            && Lots.TryGetValue(p.Key, out var lot) && lot.Qty == 1 && lot.Type == p.Type
            && lot.Account == p.Account && !lot.Missing;

        internal bool Tap(Part target, bool empty)
        {
            if (!Vessel(target)) return false;
            // A free fill establishes a zero-cost liquid layer even when the
            // water's quoted value rises. A top-up dilutes previous contents.
            Record(Id("liquid.tap/" + (empty ? "fill" : "mix")), Kind.Move, target.Key,
                d => d.E.InternalCost = 0);
            return true;
        }

        internal bool Pour(Part from, Part to, bool emptyTarget, int used, int volume, decimal liquid,
            Part returned)
        {
            if (!Vessel(from) || used <= 0 || used > volume ||
                to != null && (!Vessel(to) || from.Key == to.Key)) return false;
            bool estimated;
            decimal? share;
            if (returned != null)
            {
                if (to == null || used != volume || !Vessel(returned) || from.Key != returned.Key ||
                    returned.Weight <= 0 || returned.Weight >= from.Weight) return false;
                share = 1m - returned.Weight / from.Weight;
                estimated = true;
            }
            else share = LiquidShare(from.Key, liquid, from.Weight, out estimated);
            if (!share.HasValue) return false;
            decimal fraction = share.Value * used / volume;
            string id = to == null ? "liquid.drain" :
                "liquid.move/" + (Lots[from.Key].Reserve > 0 ? "reserved/" : "") +
                (emptyTarget ? "fill/" : "mix/") + (used == volume ? "empty" : "partial");
            Record(Id(id), to == null ? Kind.Use : Kind.Move, from.Key + (to == null ? "" : " → " + to.Key), d =>
            {
                var source = d.Get(from.Key);
                decimal gross = Round(source.Cost * fraction);
                decimal net = Math.Max(gross - source.Reserve, Math.Min(gross, Round(source.Net * fraction)));
                if (returned != null)
                {
                    // Match the same retained-bottle rounding used for drinking.
                    gross = source.Cost - Round(source.Cost * returned.Weight / from.Weight);
                    net = source.Net - Round(source.Net * returned.Weight / from.Weight);
                    gross = Math.Max(net, Math.Min(gross, net + source.Reserve));
                }
                source.Cost -= gross;
                source.Reserve -= gross - net;
                source.Estimated |= estimated || used < volume;
                d.E.Estimated = source.Estimated || gross != net;
                if (to != null)
                {
                    var target = d.Get(to.Key);
                    target.Cost += gross;
                    target.Reserve += gross - net;
                    target.Estimated |= d.E.Estimated;
                }
                d.Pair(to == null ? A.Loss : A.Goods, A.Goods, net, Flow.None, from.Key);
            });
            return true;
        }
    }
}
