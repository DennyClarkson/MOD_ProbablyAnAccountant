using System;
using System.Collections.Generic;

namespace ProbablyAccountant
{
    internal sealed class TAccount
    {
        // Different goods on the same voucher can carry the very same
        // amount. Keep the originating line rather than matching on amount.
        internal readonly struct Posting
        {
            public readonly int Index;
            public readonly A Against;
            readonly Line source;
            public string Item => source.Item;
            public decimal Amount => source.Amount;
            public Posting(int index, A against, Line line)
            {
                Index=index;
                Against=against;
                source=line;
            }
        }
        public readonly List<Posting> Left=new List<Posting>();
        public readonly List<Posting> Right=new List<Posting>();
        internal int NonCash;
        public decimal Open,Dr,Cr;
        public decimal Closing=>Open+Dr-Cr;

        // This is the working book. It intentionally includes the unclosed day.
        // Opening imports are visible as individual vouchers on the installation day.
        public TAccount(Book b,A account,int from,int to)
        {
            var prior=b.LastClose(Math.Min(to,from-1));
            Open=prior?.End[account]??0;
            for(int i=prior?.Next??0;i<b.Journal.Count;i++)
            {
                var e=b.Journal[i];
                if(e.Day>to) break;
                if(account==A.Cash && e.Day>=from && Report.InFlow(b,e,Flow.None,true)) NonCash++;
                foreach(var l in e.Lines)
                {
                    if(e.Day<from) Open+=l.Delta(account);
                    else if(l.Debit==account) { Dr+=l.Amount; Left.Add(new Posting(i,l.Credit,l)); }
                    else if(l.Credit==account) { Cr+=l.Amount; Right.Add(new Posting(i,l.Debit,l)); }
                }
            }
        }
    }
}
