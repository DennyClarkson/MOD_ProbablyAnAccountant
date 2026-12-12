using System;
using System.Linq;

namespace ProbablyAccountant
{
    // The shell stays put on a transfer, including its own allowance.
    // Recompute this split only when the entire lot is revalued.
    internal readonly struct BottleCost
    {
        internal readonly decimal Cost, Reserve;
        internal decimal Net => Cost - Reserve;
        internal BottleCost(decimal cost, decimal reserve) { Cost = cost; Reserve = reserve; }

        internal bool Fits(Lot lot) => lot.Qty == 1 &&
            (lot.Account == A.Goods || lot.Account == A.Raw || lot.Account == A.Wip && lot.Reserve == 0)
            && Reserve >= 0 && Reserve <= lot.Reserve && Cost >= Reserve && Net <= lot.Net;
    }

    internal sealed partial class Book
    {
        // Legacy roots only prove contents added since an empty state. A bottle bought
        // with contents has a combined price and needs a BASE split instead.
        decimal? ContentsCost(string key, int before, out decimal? sinceRevaluation)
        {
            sinceRevaluation = null;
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
                    // New fills did not participate in the last write-down.
                    sinceRevaluation ??= change;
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
                    if (Is("liquid.move/reserved/"))
                        return e.Id.Contains("/empty#") && e.Item.StartsWith(key + " → ", StringComparison.Ordinal)
                            ? change : (decimal?)null;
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

        static BottleCost Split(Lot lot, decimal cost, decimal net)
        {
            cost = Math.Max(0, Math.Min(cost, lot.Cost));
            decimal reserve = Math.Max(cost - lot.Net, Math.Min(Math.Min(cost, lot.Reserve), cost - net));
            return new BottleCost(cost, reserve);
        }

        static BottleCost RevalueShell(Lot lot, decimal cost) =>
            Split(lot, cost, lot.Cost == 0 ? 0 : Round(lot.Net * cost / lot.Cost));

        internal BottleCost? ShellBasis(string key, decimal liquid, decimal total, out bool estimated)
        {
            estimated = false;
            if (!Lots.TryGetValue(key, out var lot) || lot.Qty != 1 || lot.Missing ||
                (lot.Account != A.Goods && lot.Account != A.Raw)) return null;
            if (lot.Shell.HasValue) return lot.Shell;
            if (lot.Cost == 0) return new BottleCost(0, 0);
            decimal? amount = ContentsCost(key, Journal.Count, out var sinceRevaluation);
            if (amount.HasValue && amount >= 0 && amount <= lot.Cost)
            {
                decimal cost = lot.Cost - amount.Value;
                if (lot.Reserve == 0) return new BottleCost(cost, 0);
                // At a proven empty state any existing allowance belongs to
                // the shell. Otherwise use the gross at the last revaluation.
                decimal gross = lot.Cost - (sinceRevaluation ?? amount.Value);
                if (gross >= cost && gross >= lot.Reserve)
                    return Split(lot, cost, Round((gross - lot.Reserve) * cost / gross));
            }
            if (liquid <= 0 || liquid >= total) return null;
            estimated = true;
            return Split(lot, lot.Cost - Round(lot.Cost * liquid / total), lot.Net - Round(lot.Net * liquid / total));
        }

        // Split the liquid alone. A full draw consumes the exact remainder,
        // even when earlier volume apportionments were rounded to cents.
        static BottleCost DrawLiquid(Lot lot, BottleCost shell, int used, int volume)
        {
            if (!shell.Fits(lot) || used <= 0 || used > volume) throw new ArgumentException("Invalid draw");
            decimal Share(decimal value) => used == volume ? value : Math.Min(value, Round(value * used / volume));
            decimal cost = Share(lot.Cost - shell.Cost);
            decimal net = Math.Max(cost - (lot.Reserve - shell.Reserve),
                Math.Min(cost, Share(lot.Net - shell.Net)));
            lot.Cost -= cost;
            lot.Reserve -= cost - net;
            lot.Shell = shell;
            return new BottleCost(cost, cost - net);
        }

        // An estimated transfer belongs to the liquid. Once that liquid
        // is gone an independently priced empty bottle can be exact again.
        // Stop at any different source, change of basis, gap or missing item.
        // Transfers already recorded keep their own estimate flags.
        void EmptyShell(string key, Lot lot)
        {
            if (!lot.Estimated || lot.Missing || lot.Reserve != 0 || lot.Shell?.Cost != lot.Cost ||
                !key.StartsWith("item/", StringComparison.Ordinal)) return;
            bool filledEmpty = false;
            foreach (int index in PreviousMentions(key, Journal.Count))
            {
                var e = Journal[index];
                if (e.Missing) return;
                bool Is(string prefix) => e.Id.StartsWith(prefix, StringComparison.Ordinal);
                if (e.Kind == Kind.Move && (Is("liquid.move/") || Is("liquid.tap/") || Is("wine.water#")))
                {
                    if (Is("liquid.tap/fill#") || (Is("liquid.move/fill/") || Is("liquid.move/reserved/fill/")) &&
                        e.Item.EndsWith(" → " + key, StringComparison.Ordinal)) filledEmpty = true;
                    continue;
                }
                if (e.Kind == Kind.Use && (Is("fountain.cost#") || Is("liquid.drain#")) ||
                    e.Kind == Kind.Start && Is("harvest.start#")) continue;
                if (e.Kind == Kind.Finish && (Is("water.collect#") || Is("water.collect/fill#") ||
                    Is("water.purify#")) && e.Item.EndsWith(" → " + key, StringComparison.Ordinal))
                {
                    filledEmpty |= Is("water.collect/fill#");
                    continue;
                }
                if (!e.Estimated && (e.Kind == Kind.Gift || e.Kind == Kind.Finish && Is("print.bottle.finish#")
                    || filledEmpty && (e.Kind == Kind.Buy || e.Kind == Kind.Opening))
                    && TraceCost(index, key) == lot.Cost) lot.Estimated = false;
                return;
            }
        }

        internal bool SellWater(string key, decimal liquid, decimal total, int used, int volume)
        {
            var shell = ShellBasis(key, liquid, total, out bool estimated);
            if (!shell.HasValue || used <= 0 || used > volume) return false;
            Record(Id("fountain.cost"), Kind.Use, key, d =>
            {
                var source = d.Get(key);
                var sold = DrawLiquid(source, shell.Value, used, volume);
                // A pool may contain a different physical unit next time.
                if (!key.StartsWith("item/", StringComparison.Ordinal)) source.Shell = null;
                source.Estimated |= estimated || used < volume && sold.Cost > 0;
                d.E.Estimated = source.EstimatedBasis(sold.Reserve);
                if (used == volume) EmptyShell(key, source);
                d.Pair(A.Cost, source.Account, sold.Net, Flow.None, key);
            });
            return true;
        }

        bool Vessel(Part p) => p != null && p.Account == A.Goods && p.Qty == 1
            && p.Key.StartsWith("item/", StringComparison.Ordinal)
            && Lots.TryGetValue(p.Key, out var lot) && lot.Qty == 1 && lot.Type == p.Type
            && lot.Account == p.Account && !lot.Missing;

        BottleCost? BeforeFill(Part target, bool empty, decimal liquid, out bool estimated)
        {
            if (!empty) return ShellBasis(target.Key, liquid, target.Weight, out estimated);
            estimated = false;
            var lot = Lots[target.Key];
            return new BottleCost(lot.Cost, lot.Reserve);
        }

        internal bool Tap(Part target, bool empty, decimal liquid = 0)
        {
            if (!Vessel(target)) return false;
            var shell = BeforeFill(target, empty, liquid, out bool estimated);
            if (!shell.HasValue) return false;
            Record(Id("liquid.tap/" + (empty ? "fill" : "mix")), Kind.Move, target.Key, d =>
            {
                var lot = d.Get(target.Key);
                lot.Shell = shell;
                if (empty) EmptyShell(target.Key, lot);
                lot.Estimated |= estimated;
                d.E.Estimated = estimated;
                d.E.InternalCost = 0;
            });
            return true;
        }

        internal bool Pour(Part from, Part to, bool emptyTarget, int used, int volume, decimal liquid,
            Part returned, decimal targetLiquid = 0)
        {
            if (!Vessel(from) || used <= 0 || used > volume || to == null && used != volume ||
                to != null && (!Vessel(to) || from.Key == to.Key)) return false;
            bool estimated, targetEstimate = false;
            BottleCost? shell;
            if (returned != null)
            {
                if (to == null || used != volume || !Vessel(returned) || from.Key != returned.Key ||
                    returned.Weight <= 0 || returned.Weight >= from.Weight) return false;
                // Finished wine uses the same retained-bottle rounding as drinking.
                var lot = Lots[from.Key];
                shell = Split(lot, Round(lot.Cost * returned.Weight / from.Weight),
                    Round(lot.Net * returned.Weight / from.Weight));
                estimated = true;
            }
            else shell = ShellBasis(from.Key, liquid, from.Weight, out estimated);
            var destination = to == null ? null : BeforeFill(to, emptyTarget, targetLiquid, out targetEstimate);
            if (!shell.HasValue || to != null && !destination.HasValue) return false;
            string id = to == null ? "liquid.drain" :
                "liquid.move/" + (Lots[from.Key].Reserve > 0 ? "reserved/" : "") +
                (emptyTarget ? "fill/" : "mix/") + (used == volume ? "empty" : "partial");
            Record(Id(id), to == null ? Kind.Use : Kind.Move, from.Key + (to == null ? "" : " → " + to.Key), d =>
            {
                var source = d.Get(from.Key);
                var moved = DrawLiquid(source, shell.Value, used, volume);
                source.Estimated |= estimated || used < volume && moved.Cost > 0;
                d.E.Estimated = source.EstimatedBasis(moved.Reserve) || targetEstimate;
                if (to != null)
                {
                    var target = d.Get(to.Key);
                    target.Shell = destination;
                    if (emptyTarget) EmptyShell(to.Key, target);
                    target.Cost += moved.Cost;
                    target.Reserve += moved.Reserve;
                    target.Estimated |= source.Estimated || targetEstimate;
                }
                if (used == volume && returned == null) EmptyShell(from.Key, source);
                d.Pair(to == null ? A.Loss : A.Goods, A.Goods, moved.Net, Flow.None, from.Key);
            });
            return true;
        }
    }
}
