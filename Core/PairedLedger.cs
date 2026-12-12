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
            e.Lines.Count==0 && e.Kind!=Kind.Seal && e.Kind!=Kind.Policy;

        internal readonly List<Posting> Rows=new List<Posting>();
        internal readonly Balance Opening, Closing;
        internal readonly decimal Dr, Cr;
        internal readonly int Count, Page, Pages, Memos, NonCash, Pending, Estimates;
        internal readonly bool Observed;

        internal PairedLedger(Book book,int from,int to,A? account,int page,int size)
        {
            if(size<=0) throw new ArgumentOutOfRangeException(nameof(size));
            var prior=book.LastClose(from-1);
            var totals=prior?.End.Copy()??new Totals();
            int first=book.FirstIndex(from);
            // A disabled interval can leave postings without an intervening seal.
            for(int i=prior?.Next??0;i<first;i++)
                foreach(var line in book.Journal[i].Lines) totals.Apply(line);
            Opening=new Balance(totals,account);
            Observed=from<=book.Day && book.Day<=to;
            for(int i=first;i<book.Journal.Count;i++)
            {
                var e=book.Journal[i];
                if(e.Day>to) break;
                Observed=true;
                if(account==A.Cash && Report.InFlow(book,e,Flow.None,true)) NonCash++;
                if(!account.HasValue && Memo(e)) Memos++;
                bool included=!account.HasValue;
                foreach(var line in e.Lines)
                {
                    var row=new Posting(i,line,account);
                    if(!row.Left.HasValue && !row.Right.HasValue) continue;
                    included=true;
                    totals.Apply(line);
                    if(row.Left.HasValue) Dr+=line.Amount;
                    if(row.Right.HasValue) Cr+=line.Amount;
                    // Retain only the selected page, or the last actual page
                    // when returning to an offset that no longer exists.
                    int current=Count++/size;
                    if(current>Math.Max(0,page)) continue;
                    if(current!=Page) { Rows.Clear(); Page=current; }
                    Rows.Add(row);
                }
                if(included && Reconciliation.Pending(e)) Pending++;
                if(included && Reconciliation.Estimate(e)) Estimates++;
            }
            Pages=1+Math.Max(0,Count-1)/size;
            Closing=new Balance(totals,account);
        }
    }
}
