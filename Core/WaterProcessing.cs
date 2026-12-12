namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        // A failed cost match does not erase the measured pre-run split.
        // Otherwise the next draw prices the new water out of the old shell.
        internal void ReviewWater(Part target, int volume, decimal liquid)
        {
            Record(Id("water.check"), Kind.Issue, target.Key, d =>
            {
                d.E.Missing = true;
                if (!Vessel(target) || volume < 0) return;
                var shell = BeforeFill(target, volume == 0, liquid, out bool estimated);
                if (!shell.HasValue || !shell.Value.Fits(Lots[target.Key])) return;
                var lot = d.Get(target.Key);
                lot.Shell = shell;
                lot.Estimated |= d.E.Estimated = estimated;
            });
        }

        // Only the added cost passes through WIP. A filled tank stays one
        // unit of goods, with its existing shell and any allowance intact.
        internal bool ProcessWater(Part target, int volume, decimal liquid, bool purify,
            Entry stored, Entry invoice, int row, decimal? amount, bool split)
        {
            if (!Vessel(target) || volume < 0 || purify && volume == 0 ||
                stored != null && invoice != null || stored == null && (amount == null || amount < 0 ||
                amount > 0 && invoice == null)) return false;
            var shell = BeforeFill(target, volume == 0, liquid, out bool estimated);
            if (!shell.HasValue || !shell.Value.Fits(Lots[target.Key])) return false;

            string job = Id("water.batch");
            Record(Id("water.start"), Kind.Start, job, d => d.Add(new Part(job, job, 1, 1, A.Wip), 0));
            bool assigned = stored != null ? ReclassifyPower(job, stored) :
                amount == 0 || AssignConverter(job, invoice, row, amount, split);
            if (!assigned)
            {
                // A reused or invalid meter cannot leave a live placeholder.
                Use(Id("water.check"), new Part(job, job, 1, 1, A.Wip), A.Expense);
                return false;
            }
            string action = purify ? "water.purify" : volume == 0 ? "water.collect/fill" : "water.collect";
            Record(Id(action), Kind.Finish, job + " → " + target.Key, d =>
            {
                var work = d.Get(job);
                var bottle = d.Get(target.Key);
                work.Qty = 0;
                bottle.Shell = shell;
                bottle.Cost += work.Net;
                bottle.Missing |= d.E.Missing = work.Missing;
                bottle.Estimated |= d.E.Estimated = work.Estimated || estimated;
                d.Pair(A.Goods, A.Wip, work.Net, Flow.None, target.Key);
            });
            return true;
        }
    }
}
