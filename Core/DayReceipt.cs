using System;
using System.Linq;

namespace ProbablyAccountant
{
    // A short, additive explanation of yesterday's profit. Retain a direct
    // voucher link only when that voucher explains the entire amount.
    internal sealed class DayReceipt
    {
        internal readonly A[] Accounts;
        internal readonly decimal Amount;
        internal int Source { get; private set; }=-1;
        internal int Vouchers { get; private set; }
        DayReceipt(Totals totals,A[] accounts)
        {
            Accounts=accounts;
            foreach(var a in accounts) Amount-=totals[a];
        }

        internal static DayReceipt[] Lines(Book book,Report day)
        {
            if(day.From!=day.To || day.Days!=1 || !book.IsClosed(day.To))
                throw new ArgumentException("One closed day required",nameof(day));
            var active=Book.Income.Where(a=>day.Activity[a]!=0)
                .OrderByDescending(a=>Math.Abs(day.Activity[a])).ToArray();
            if(active.Length==0) return Array.Empty<DayReceipt>();
            var lines=new DayReceipt[Math.Min(4,active.Length)];
            for(int i=0;i<lines.Length;i++)
                lines[i]=new DayReceipt(day.Activity,i==3 && active.Length>4?active.Skip(3).ToArray():new[]{active[i]});
            for(int i=day.FirstPosting;i<day.AfterPostings;i++)
            {
                var entry=book.Journal[i];
                if(entry.Day!=day.To || entry.Lines.Count==0 || !Report.ActivityEntry(entry)) continue;
                foreach(var line in lines)
                {
                    // A compound voucher can have nonzero components that
                    // cancel within a group. Keep every contributing source.
                    if(ShopSummary.Touches(entry,line.Accounts))
                        line.Source=++line.Vouchers==1?i:-1;
                }
            }
            return lines;
        }
    }
}
