using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    internal static class JournalRowTests
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new Exception("Journal rows: " + reason);
        }

        internal static void Run()
        {
            // Same shape as an outing with two other noncash movements.
            var trip=new Book("quiet",21);
            trip.Opening(A.Cash,14);
            trip.Close(21,14);
            var first=trip.Journal.Count;
            for(int i=0;i<6;i++) trip.Gift(trip.Id("scavenge"),new Part("pool/junk","junk"));
            for(int i=0;i<5;i++) trip.Use(trip.Id("afterhours.abandon"),new Part("pool/junk","junk"),A.Loss);
            var preview=JournalRows.Memos(trip,22,22);
            var t=new PairedLedger(trip,22,22,null,0,5);
            Check(t.Count==0 && t.Memos==11 && preview.Rows==2 && preview.Vouchers==t.Memos &&
                preview.Newest(1).First==first && preview.Newest(1).Count==6 && preview.Newest(0).Count==5,
                "quiet ledger preserves the original outing vouchers");
            trip.Close(22,14);
            trip.Gift(trip.Id("scavenge"),new Part("pool/junk","junk"));
            Check(JournalRows.Memos(trip,22,22).Vouchers==11 && JournalRows.Memos(trip,23,23).Vouchers==1 &&
                JournalRows.Memos(trip,21,21).Vouchers==0 && trip.Cash==14,
                "closed preview excludes seals and future activity");

            trip.Use(trip.Id("theft"),new Part("pool/junk","junk"),A.Loss);
            trip.Close(23,14);
            trip.Use(trip.Id("theft"),new Part("pool/junk","junk",2),A.Loss);
            var lost=new PairedLedger(trip,24,24,null,0,5);
            var cash=new PairedLedger(trip,24,24,A.Cash,0,5);
            var prior=new PairedLedger(trip,23,23,null,0,5);
            Check(lost.Memos==1 && lost.LatestMemo==trip.Journal.Count-1 && prior.Memos==2 &&
                prior.LatestMemo==lost.LatestMemo-2 && cash.LatestMemo==-1 && cash.Memos==0,
                "memo detail obeys the displayed dates and the account filter");
            Check(trip.Journal[prior.LatestMemo].ZeroExit && !trip.Journal[lost.LatestMemo].ZeroExit &&
                trip.TraceCost(prior.LatestMemo,"pool/junk")==0 && trip.TraceCost(lost.LatestMemo,"pool/junk")==null,
                "unknown lost item stays unpriced while a confirmed free one has zero cost");

            var entries = new List<Entry>();
            Entry Add(Kind kind, string name, int day = 16)
            {
                var e = new Entry { Kind = kind, Day = day, Id = name + "#" + entries.Count, Item = "pool/junk ×1" };
                entries.Add(e);
                return e;
            }
            Add(Kind.Move, "liquid.move").InternalCost = 28.23m;
            Add(Kind.Move, "liquid.move").InternalCost = 28.23m;
            for (int i = 0; i < 11; i++) Add(Kind.Gift, "scavenge");
            for (int i = 0; i < 9; i++) Add(Kind.Use, "afterhours.abandon");
            JournalRows View() => new JournalRows(entries, 0, entries.Count);
            var actual = View();
            Check(actual.Vouchers == 22 && actual.Rows == 4 && actual.Newest(0).Count == 9 &&
                actual.Newest(1).Count == 11 && actual.Newest(2).First == 1 && actual.Newest(3).First == 0,
                "two transfers and two memo groups");
            Check(new JournalRows(entries, 0, 22, group:false).Rows == 22, "expand does not touch source");
            var filtered = new JournalRows(entries, 0, 22, new List<int>{2,3,5,6,7,12,13,15});
            Check(filtered.Rows == 5 && filtered.Newest(4).Last == 3 && filtered.Newest(3).First == 5 &&
                filtered.Newest(3).Last == 7 && filtered.Newest(0).First == 15, "no hidden holes");
            var clipped = new JournalRows(entries, 5, 10);
            Check(clipped.Rows == 1 && clipped.Newest(0).First == 5 && clipped.Newest(0).Last == 9,
                "opening and source boundaries clip a run");
            Check(new JournalRows(entries, 0, 0).Rows == 0, "empty scope");

            entries[4].Missing = true;
            entries[5].Estimated = true;
            entries[6].InternalCost = 0;
            entries[7].Id = "scavenge.roll#7";
            entries[8].Kind = Kind.Issue;
            entries[9].Item = "";
            entries[10].Lines.Add(new Line {Debit = A.Wip, Credit = A.Goods, Amount = 3});
            Check(View().Rows == 12, "keep flagged, unknown, transfer and cost rows");
            Add(Kind.Use,"afterhours.abandon",17);
            Add(Kind.Use,"front.clear",17);
            Add(Kind.Use,"front.clear",17);
            Check(View().Rows == 14 && View().Newest(0).Count == 2 && View().Newest(1).Count == 1,
                "do not cross days or sources");
            // Expand every row in order. This also covers pages cut through
            // runs, non-zero offsets and filtered indexes spanning many days.
            var rnd = new Random(902);
            var subset = new List<int>();
            for(int i=0;i<4000;i++)
            {
                if(rnd.Next(4)>0) subset.Add(entries.Count);
                if(rnd.Next(3)>0) Add(Kind.Gift,"scavenge",18+i/19);
                else Add(Kind.Use,"afterhours.abandon",18+i/19);
            }
            foreach(bool folded in new[]{true,false})
                foreach(var pick in new[]{null,subset})
                {
                    var page = new JournalRows(entries,25,entries.Count,pick,folded);
                    var indices = pick ?? Enumerable.Range(25, entries.Count-25).ToList();
                    int next=indices.Count;
                    for(int i=0;i<page.Rows;i++)
                    {
                        var row=page.Newest(i);
                        for(int j=row.Last;j>=row.First;j--)
                            Check(indices[--next]==j && entries[j].Day==entries[row.First].Day &&
                                entries[j].Kind==entries[row.First].Kind, "lossless reverse order");
                    }
                    Check(next==0 && page.Vouchers==indices.Count, "complete coverage");
                }
            Console.WriteLine("Journal: dense zero-cost rows, gaps, flags, filters, pagination and expansion passed.");
        }
    }
}
