using System;

namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        internal const string RecyclingPrefix = "recycle/progress/";

        // An output bar belongs to its numbered machine. It contributes cost
        // to the same disposal, never another weight for allocating proceeds.
        static decimal TakeRecycling(Draft d, Part machine, Lot body, A destination)
        {
            if (d.E.Kind != Kind.Sell && d.E.Kind != Kind.Use && d.E.Kind != Kind.Start) return 0;
            string key = RecyclingPrefix + machine.Key;
            var work = d.Get(key);
            if (work?.Account != A.Wip || work.Qty <= 0) return 0;
            var progress = new Part(key, work.Type, work.Qty, 1, A.Wip);
            d.E.Item += " · " + Detail(new[] { progress });
            if (body?.Account != A.Equipment || body.Qty != 1 || body.Type != machine.Type ||
                machine.Qty != 1 || machine.RecyclerProgress != work.Qty || work.Type != key)
            {
                d.E.Missing = true;
                d.Take(progress, A.Suspense, out _);
                return 0;
            }
            return d.Take(progress, destination, out _);
        }

        // Stocktaking cannot establish why the machine left. Keep the link to
        // both lots, even for zero-basis work, without revising a closed day.
        internal void ReviewRecycling(string machineKey)
        {
            string key = RecyclingPrefix + machineKey;
            if (!Lots.TryGetValue(key, out var work) || work.Account != A.Wip || work.Qty <= 0) return;
            var progress = new Part(key, work.Type, work.Qty, 1, A.Wip);
            Record(Id("recycle.orphan"), Kind.Use, machineKey + " · " + Detail(new[] { progress }), d =>
            {
                d.E.Missing = true;
                d.Take(progress, A.Suspense, out _);
            });
        }
    }
}
