using System;
using System.Collections.Generic;

namespace ProbablyAccountant
{
    internal enum ActivityFilter { All, Received, Paid, Activity }

    // Only recognised cash movements go into receipts/payments. Keep both
    // directions even for a single voucher with cash on opposite sides.
    internal struct CashMovements
    {
        internal struct Sides
        {
            internal decimal Received, Paid;
            internal decimal Net=>Received-Paid;
            internal void Add(decimal amount)
            {
                if(amount>0) Received+=amount;
                else if(amount<0) Paid-=amount;
            }
        }
        internal Sides Operating, Investing, Financing, Unknown;
        internal decimal Received=>Operating.Received+Investing.Received+Financing.Received;
        internal decimal Paid=>Operating.Paid+Investing.Paid+Financing.Paid;
        internal bool HasUnknown=>Unknown.Received!=0 || Unknown.Paid!=0;
        internal void Add(Flow flow,decimal amount)
        {
            if(amount==0) return;
            switch(flow)
            {
                case Flow.Operating: Operating.Add(amount); break;
                case Flow.Investing: Investing.Add(amount); break;
                case Flow.Financing: Financing.Add(amount); break;
                default: Unknown.Add(amount); break;
            }
        }

        static bool Included(Line line,ActivityFilter filter,Flow? flow)
        {
            if(flow.HasValue && line.Flow!=flow) return false;
            if(filter!=ActivityFilter.Received && filter!=ActivityFilter.Paid) return true;
            if(line.Flow==Flow.None || line.Flow==Flow.Unclassified) return false;
            return (filter==ActivityFilter.Received?line.Debit:line.Credit)==A.Cash;
        }

        // The same predicate drives the journal's drill-down and amount
        // column. An operating inflow must not pick up an investing cash leg.
        internal static decimal Amount(Entry entry,ActivityFilter filter,Flow? flow=null)
        {
            decimal amount=0;
            foreach(var line in entry.Lines)
                if(Included(line,filter,flow)) amount+=line.Delta(A.Cash);
            return amount;
        }

        internal static bool Matches(Book book,Entry entry,ActivityFilter filter,Flow? flow=null)
        {
            if(filter==ActivityFilter.All) return true;
            if(!Report.ActivityEntry(entry) || entry.Day!=book.Day && !book.IsClosed(entry.Day)) return false;
            if(filter==ActivityFilter.Activity) return entry.Lines.Count>0;
            foreach(var line in entry.Lines) if(Included(line,filter,flow)) return true;
            return false;
        }
    }

    // The formal report stops at the last closed day. To give the red book
    // a preview we extend its activity by today's events only, on a copy.
    // A previous unfinished tail is never a trading day after a restart.
    internal sealed class ShopSummary
    {
        internal readonly Totals Activity;
        internal readonly CashMovements Moves;
        internal readonly bool Open, Gap, Estimated, Provisional;
        readonly decimal stock, equipment, correctedOpening;
        internal readonly int Days;
        internal readonly decimal? Cash;
        internal decimal Revenue=>-Activity[A.Sales];
        internal decimal Gross=>Revenue-Activity[A.Cost];
        internal decimal Profit=>Activity.Earnings;
        internal decimal CashChange=>Activity[A.Cash];

        internal ShopSummary(Book book,int from,int to,Report closed=null)
        {
            if(from<1 || from>to || to>book.Day) throw new ArgumentOutOfRangeException(nameof(from));
            Open=to==book.Day;
            int cutoff=Open?to-1:to;
            if(closed!=null && (closed.From!=from || closed.To!=cutoff))
                throw new ArgumentException("Different statement period",nameof(closed));
            if(closed==null && cutoff>=from) closed=new Report(book,from,cutoff);
            if(closed!=null && cutoff>=from)
            {
                Activity=Open?closed.Activity.Copy():closed.Activity;
                Moves=closed.Moves;
                stock=closed.StockDifference; equipment=closed.CountedEquipment;
                correctedOpening=closed.CorrectedOpening;
                Days=closed.Days;
                Gap=closed.Gap;
                Estimated=closed.Estimated;
                Provisional=closed.Provisional || closed.Missing || closed.End[A.Suspense]!=0;
            }
            else Activity=new Totals();
            if(!Open)
            {
                // The last known close before a gap is not a closing balance
                // for a date inside the gap.
                if(book.IsClosed(to)) Cash=closed.Cash;
                return;
            }
            Cash=book.Cash;
            Days++;
            var moves=Moves;
            bool todayEstimate=book.LastClose(to-1)?.OpeningEstimate??false;
            Provisional|=book.Balance(A.Suspense)!=0;
            foreach(var e in book.Entries(to,to))
            {
                if(e.Kind==Kind.Gap) {Gap=true; todayEstimate=false;}
                todayEstimate|=e.Estimated;
                Provisional|=Reconciliation.Pending(e);
                if(!Report.ActivityEntry(e)) continue;
                foreach(var line in e.Lines)
                {
                    Activity.Apply(line);
                    if(StockEvidence.CountPair(line))
                    {
                        if(line.Debit==A.Equipment || line.Credit==A.Equipment) equipment-=line.Delta(A.Suspense);
                        else stock-=line.Delta(A.Suspense);
                    }
                    else if(StockEvidence.OpeningCorrection(e,line)) correctedOpening+=line.Amount;
                    moves.Add(line.Flow,line.Delta(A.Cash));
                }
            }
            Estimated|=todayEstimate;
            Moves=moves;
        }

        internal static bool Touches(Entry entry,A[] accounts)
        {
            foreach(var line in entry.Lines)
                if(Array.IndexOf(accounts,line.Debit)>=0 || Array.IndexOf(accounts,line.Credit)>=0) return true;
            return false;
        }

        // Both profit and each adjustment from profit to cash use the
        // selected accounts' credit movement less their debit movement.
        // The caller selects matching days with CashMovements.Matches.
        internal static decimal Contribution(Entry entry,A[] accounts)
        {
            if(!Report.ActivityEntry(entry)) return 0;
            decimal result=0;
            foreach(var line in entry.Lines)
            {
                if(StockEvidence.CountPair(line) || StockEvidence.OpeningCorrection(entry,line)) continue;
                if(Array.IndexOf(accounts,line.Credit)>=0) result+=line.Amount;
                if(Array.IndexOf(accounts,line.Debit)>=0) result-=line.Amount;
            }
            return result;
        }

        // Every non-cash, non-income side contributes minus its debit change
        // to cash minus profit. The buckets are exhaustive and disjoint.
        // They describe balance movements, not inferred purchases or receipts.
        static readonly (string Key,A[] Accounts)[] effects=
        {
            ("whyStock",new[]{A.Raw,A.Wip,A.Goods,A.Energy}),
            ("whyRent",new[]{A.RentDue}),
            ("whyEquipment",new[]{A.Equipment,A.Accum}),
            ("whyShop",new[]{A.Shop}),
            ("whyDebt",new[]{A.Debt}),
            ("whyReceivable",new[]{A.Receivable}),
            ("whyPrepaid",new[]{A.Prepaid}),
            ("whyPayable",new[]{A.Payable}),
            ("whyOwner",new[]{A.Capital,A.Draw,A.Retained}),
            ("whyUnknown",new[]{A.Suspense})
        };
        internal IEnumerable<(string Key,decimal Effect,A[] Accounts)> Differences()
        {
            foreach(var effect in effects)
            {
                decimal amount=0;
                foreach(var a in effect.Accounts) amount-=Activity[a];
                // Net both sides of noncash inventory measurements. Leaving
                // them gross makes one count look like cash paid and received.
                if(effect.Key=="whyStock") amount+=stock;
                if(effect.Key=="whyEquipment") amount+=equipment;
                if(effect.Key=="whyOwner") amount-=correctedOpening;
                if(effect.Key=="whyUnknown") amount-=stock+equipment-correctedOpening;
                yield return (effect.Key,amount,effect.Accounts);
            }
        }
    }
}
