using System;
using System.Collections.Generic;

namespace ProbablyAccountant
{
    internal sealed class TAccount
    {
        public readonly List<(int Index,A Against,decimal Amount)> Left=new List<(int,A,decimal)>();
        public readonly List<(int Index,A Against,decimal Amount)> Right=new List<(int,A,decimal)>();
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
                foreach(var l in e.Lines)
                {
                    if(e.Day<from) Open+=l.Delta(account);
                    else if(l.Debit==account) { Dr+=l.Amount; Left.Add((i,l.Credit,l.Amount)); }
                    else if(l.Credit==account) { Cr+=l.Amount; Right.Add((i,l.Debit,l.Amount)); }
                }
            }
        }
    }
}
