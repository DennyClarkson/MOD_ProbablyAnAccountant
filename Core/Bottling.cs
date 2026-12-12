using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        // Physical work in progress keeps the bottle's key. Any sale, return
        // or loss before completion must still find the same single unit.
        internal bool BottleInputs(string id, Part bottle, Part[] inputs, bool start, bool incomplete = false)
        {
            if (ids.Contains(id)) return true;
            if (bottle == null || inputs == null || bottle.Qty != 1 || bottle.Account != A.Goods
                || !bottle.Key.StartsWith("item/", StringComparison.Ordinal)
                || !Lots.TryGetValue(bottle.Key, out var existing) || existing.Qty != 1
                || existing.Type != bottle.Type || existing.Account != A.Goods
                || inputs.Any(p => p == null || p.Key == bottle.Key || p.Qty <= 0
                    || (p.Account != A.Goods && p.Account != A.Raw))) return false;
            Record(id, start ? Kind.Start : Kind.Move, Detail(inputs) + " → " + bottle.Key, d =>
            {
                d.E.Missing = incomplete;
                decimal additions = 0;
                foreach (var part in inputs)
                    additions += d.Take(part, start ? A.Wip : A.Goods, out _);
                if (start)
                {
                    decimal body = d.Take(bottle, A.Wip, out _);
                    d.Add(new Part(bottle.Key, bottle.Type, 1, 0, A.Wip), body + additions);
                }
                else
                {
                    var lot = d.Get(bottle.Key);
                    lot.Cost += additions;
                    lot.Missing |= d.E.Missing;
                    lot.Estimated |= d.E.Estimated;
                    d.E.Missing = lot.Missing;
                    d.E.Estimated = lot.Estimated;
                }
            });
            return true;
        }
    }
}
