using System;
using System.Collections.Generic;

namespace ProbablyAccountant
{
    // The working book includes today's activity and the actual opening and
    // restart vouchers. Never reconstruct pairs by matching amounts or dates.
    internal sealed class PairedLedger
    {
        internal readonly struct Posting
        {
            internal readonly int Index;
            internal readonly Line Line;
            // In a single account the occupied side names the contra account.
            internal readonly A? Left, Right;
            internal Posting(int index, Line line, A? account)
            {
                Index=index;
                Line=line;
                Left=account==null?line.Debit:account==line.Debit?line.Credit:(A?)null;
                Right=account==null?line.Credit:account==line.Credit?line.Debit:(A?)null;
            }
        }

        static readonly A[] Accounts=(A[])Enum.GetValues(typeof(A));
        internal readonly struct Balance
        {
            internal readonly decimal? Left, Right;
            internal Balance(Totals totals,A? account)
            {
                if(account.HasValue)
                {
                    decimal net=totals[account.Value];
                    Left=net>=0?net:(decimal?)null;
                    Right=net<0?-net:(decimal?)null;
                    return;
                }
                decimal dr=0,cr=0;
                foreach(A a in Accounts)
                {
                    decimal net=totals[a];
                    if(net>0) dr+=net;
                    else cr-=net;
                }
                Left=dr;
                Right=cr;
            }
        }

        internal static bool Memo(Entry e) =>
            e.Lines.Count==0 && e.Kind!=Kind.Seal && e.Kind!=Kind.Policy && !StockEvidence.Extra(e);

        internal readonly List<Posting> Rows=new List<Posting>();
        internal readonly Balance Opening, Closing;
        internal readonly decimal Dr, Cr;
        internal readonly int Count, Page, Pages, Memos, NonCash, Pending, Estimates;
        internal readonly int LatestMemo=-1;
        internal readonly bool Observed;

        // A multi-account export visits the journal in order once. Each
        // account sees a voucher at most once, even for a wholesale receipt
        // with several lines on the same side. Retain offsets instead of
        // copying posting rows for all accounts at the same time.
        internal static IEnumerable<(A Account,PairedLedger Ledger)> ByAccount(Book book,int from,int to)
        {
            var hits=new List<int>[Accounts.Length];
            foreach(var a in Accounts) hits[(int)a]=new List<int>();
            void Visit(A account,int i)
            {
                var list=hits[(int)account];
                if(list.Count==0 || list[list.Count-1]!=i) list.Add(i);
            }
            bool observed=from<=book.Day && book.Day<=to;
            int nonCash=0;
            for(int i=book.FirstIndex(from);i<book.Journal.Count && book.Journal[i].Day<=to;i++)
            {
                observed=true;
                if(Report.InFlow(book,book.Journal[i],Flow.None,true)) nonCash++;
                foreach(var line in book.Journal[i].Lines)
                {
                    Visit(line.Debit,i);
                    Visit(line.Credit,i);
                }
            }
            foreach(var a in Accounts)
                yield return (a,new PairedLedger(book,from,to,a,0,int.MaxValue,hits[(int)a],observed,nonCash));
        }

        internal PairedLedger(Book book,int from,int to,A? account,int page,int size)
            : this(book,from,to,account,page,size,null) { }

        // A sale normally has two lines (receipt and cost). Start a new
        // page if the next voucher would be split. Only a voucher larger
        // than a whole page may cross a page boundary. Record offsets,
        // not every hidden posting. Overshooting selects the final page.
        struct PagePlan
        {
            readonly int size,wanted;
            int used,current;
            internal int First,Skip,Length,Selected;
            internal int Pages => current+1;

            internal PagePlan(int size,int page):this()
            {
                this.size=size;
                wanted=Math.Max(0,page);
            }

            internal void Place(int position,int lines)
            {
                int offset=0;
                while(lines>0)
                {
                    if(used!=0 && lines>size-used) { used=0; current++; }
                    int n=Math.Min(lines,size-used);
                    if(current<=wanted)
                    {
                        if(used==0) { First=position; Skip=offset; Selected=current; }
                        Length=used+n;
                    }
                    used+=n;
                    offset+=n;
                    lines-=n;
                }
            }
        }

        // A sealed balance is already a complete snapshot. A disabled
        // interval may leave a tail after the last seal. Replay only that
        // tail on a copy, never mutate the book's snapshot.
        static Balance Through(Book book,int day,int limit,A? account)
        {
            var seal=book.LastClose(day);
            int first=seal?.Next??0;
            var totals=seal?.End;
            if(first==limit && totals!=null) return new Balance(totals,account);
            totals=totals?.Copy()??new Totals();
            for(int i=first;i<limit;i++)
                foreach(var line in book.Journal[i].Lines) totals.Apply(line);
            return new Balance(totals,account);
        }

        PairedLedger(Book book,int from,int to,A? account,int page,int size,List<int> hits,bool observed=false,int nonCash=0)
        {
            if(size<=0) throw new ArgumentOutOfRangeException(nameof(size));
            int first=book.FirstIndex(from);
            int through=to>=book.Day?book.Journal.Count:book.FirstIndex(to+1);
            Opening=Through(book,from-1,first,account);
            Closing=through<=first?Opening:Through(book,to,through,account);
            Observed=observed || first<through || from<=book.Day && book.Day<=to;
            bool all=!account.HasValue;
            A a=account.GetValueOrDefault();
            bool countCash=hits==null && account==A.Cash;
            if(account==A.Cash) NonCash=nonCash;
            int limit=hits?.Count??through;
            var plan=new PagePlan(size,page);
            for(int pos=hits==null?first:0;pos<limit;pos++)
            {
                int i=hits==null?pos:hits[pos];
                var e=book.Journal[i];
                if(all && Memo(e)) { Memos++; LatestMemo=i; }
                int n=0;
                foreach(var line in e.Lines)
                {
                    if(!all && line.Debit!=a && line.Credit!=a) continue;
                    if(all || line.Debit==a) Dr+=line.Amount;
                    if(!all && line.Credit==a) Cr+=line.Amount;
                    n++;
                }
                if(!all && n==0)
                {
                    if(countCash && Report.InFlow(book,e,Flow.None,true)) NonCash++;
                    continue;
                }
                if(Reconciliation.Pending(e)) Pending++;
                if(Reconciliation.Estimate(e)) Estimates++;
                plan.Place(pos,n);
                Count+=n;
            }
            if(all) Cr=Dr; // Each line is one pair with a single amount.
            Pages=plan.Pages;
            Page=plan.Selected;
            int skip=plan.Skip;
            for(int pos=plan.First;pos<limit && Rows.Count<plan.Length;pos++)
            {
                int i=hits==null?pos:hits[pos];
                foreach(var line in book.Journal[i].Lines)
                {
                    if(!all && line.Debit!=a && line.Credit!=a) continue;
                    if(skip>0) { skip--; continue; }
                    Rows.Add(new Posting(i,line,account));
                    if(Rows.Count==plan.Length) break;
                }
            }
        }
    }
}
