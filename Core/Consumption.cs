using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        // Both BASE values are for the same single serving. Preserve the
        // bottle's share of the original ceiling as well as its net cost.
        internal bool Drink(string id, Part full, Part empty, bool discarded = false)
        {
            if (ids.Contains(id)) return true;
            if (full == null || empty == null || full.Qty != 1 || empty.Qty != 1
                || full.Account != A.Goods || empty.Account != A.Goods
                || empty.Weight <= 0 || empty.Weight >= full.Weight
                || string.IsNullOrWhiteSpace(full.Key) || string.IsNullOrWhiteSpace(empty.Key)
                || !Lots.TryGetValue(full.Key, out var lot) || lot.Qty != 1 || lot.Missing
                || lot.Account != A.Goods || lot.Type != full.Type
                || (full.Key == empty.Key ? full.Type != empty.Type : Lots.ContainsKey(empty.Key)))
                return false;

            string detail = Detail(new[] { full });
            if (full.Key != empty.Key) detail += " → " + Detail(new[] { empty });
            Record(id, Kind.Use, detail, d =>
            {
                decimal Retained(decimal amount) => Math.Min(amount, Round(amount * empty.Weight / full.Weight));
                decimal net = Retained(lot.Net);
                decimal reserve = Math.Min(lot.Reserve, Retained(lot.Cost) - net);
                d.E.Estimated = true;
                d.Take(full, A.Goods, out _);
                d.Add(empty, net + reserve, reserve);
                d.Pair(discarded ? A.Loss : A.Draw, A.Goods, lot.Net - net, Flow.None, full.Key);
            });
            return true;
        }

        // A charged gift is one receipt. A conflict on either the body or
        // stored energy leaves both untouched for reconciliation.
        internal bool NewGift(string id, Part[] parts)
        {
            if (ids.Contains(id)) return true;
            if (parts == null || parts.Length == 0
                || parts.Any(p => p == null || string.IsNullOrWhiteSpace(p.Key)
                    || p.Qty <= 0 || Lots.ContainsKey(p.Key))
                || parts.Select(p => p.Key).Distinct().Count() != parts.Length) return false;
            Record(id, Kind.Gift, Detail(parts), d =>
            {
                foreach (var p in parts) d.Add(p, 0);
            });
            return true;
        }
    }
}
