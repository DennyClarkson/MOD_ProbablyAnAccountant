using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    // One stage, one voucher. Never add finished goods to the materials and
    // power that paid for them. Rebuild from the journal, never current lots.
    internal sealed class ProductionCard
    {
        internal sealed class Piece
        {
            internal string Key, Units, Label;
            internal decimal? Amount;
        }

        static readonly string[] PartsSeparator={" · "};
        internal readonly string Job, Phase;
        internal readonly List<Piece> Parts=new List<Piece>();
        internal readonly bool Output, Estimated, Missing;
        internal decimal Total {get;private set;}
        internal bool Priced=>Total!=0 || !Missing;
        internal bool Bottle {get;private set;}
        internal bool Discarded=>Output && Parts.Count==1 && Parts[0].Label=="batchDiscard";
        ProductionCard(Entry e,string job,string phase)
        {
            Job=job; Phase=phase;
            Estimated=e.Estimated;
            Missing=e.Missing;
            Output=e.Kind==Kind.Finish || e.Kind==Kind.Base;
        }

        internal static ProductionCard Read(Entry e)
        {
            if(string.IsNullOrEmpty(e.Item) || (e.Kind!=Kind.Start && e.Kind!=Kind.Finish &&
                e.Kind!=Kind.Base && e.Kind!=Kind.Power && e.Kind!=Kind.Move)) return null;
            string raw=e.Item,job,phase;
            bool bottle=e.Kind==Kind.Start && e.Id.StartsWith("wine.start#",StringComparison.Ordinal);
            bool power=e.Id.StartsWith("power.batch/",StringComparison.Ordinal);
            bool charge=e.Kind==Kind.Power || e.Kind==Kind.Move && power;
            bool release=e.Kind==Kind.Finish || e.Kind==Kind.Base;
            if(!release && !charge && e.Kind!=Kind.Start) return null;
            if(charge)
            {
                // An unassigned service invoice is an operating expense.
                if(!power && !e.Lines.Any(l=>l.Debit==A.Wip && l.Item==raw)) return null;
                if(e.Lines.Any(l=>l.Debit!=A.Wip || l.Item!=raw)) return null;
                var paid=new ProductionCard(e,raw,"batchPower");
                paid.Total=e.Lines.Sum(l=>l.Amount);
                paid.Parts.Add(new Piece{Label="batchPower",Key=raw,Amount=paid.Priced?(decimal?)paid.Total:null});
                return paid;
            }

            int split=raw.IndexOf(bottle || release?" → ":" ← ",StringComparison.Ordinal);
            if(split<=0)
            {
                // Some equipment opens a zero-cost job before measuring power.
                if(e.Kind!=Kind.Start || bottle || e.Lines.Count>0 || e.Missing || e.InternalCost.HasValue ||
                    raw.Contains(" → ") || raw.Contains(" ← ")) return null;
                var empty=new ProductionCard(e,raw,"batchFeed");
                empty.Parts.Add(new Piece {Key=raw,Label="batchOpen",Amount=0});
                return empty;
            }
            job=bottle?raw.Substring(split+3):raw.Substring(0,split);
            if(string.IsNullOrWhiteSpace(job)) return null;
            string detail=bottle?raw.Substring(0,split):raw.Substring(split+3);
            if(detail.Contains(" → ") || detail.Contains(" ← ")) return null;
            phase=e.Kind==Kind.Base?"batchBase":release?"batchOutput":power?"batchPower":"batchFeed";
            var card=new ProductionCard(e,job,phase){Bottle=bottle};
            var pieces=new Dictionary<string,Piece>(StringComparer.Ordinal);
            Piece Get(string key)
            {
                if(!pieces.TryGetValue(key,out var p))
                {
                    pieces.Add(key,p=new Piece{Key=key,Units=""});
                    card.Parts.Add(p);
                }
                return p;
            }
            foreach(string token in detail.Split(PartsSeparator,StringSplitOptions.RemoveEmptyEntries))
            {
                int n=token.LastIndexOf(" ×",StringComparison.Ordinal);
                var p=Get(n>0?token.Substring(0,n):token);
                if(n>0) p.Units+=(p.Units.Length==0?"":" · ")+token.Substring(n+1);
            }
            // On wine.start this key is also the existing shell and contents.
            // Its part is the debit for this bottle, not the whole new batch.
            if(bottle) Get(job).Label="batchBottle";
            foreach(var line in e.Lines)
            {
                if(release?line.Credit!=(e.Kind==Kind.Base?A.Suspense:A.Wip):line.Debit!=A.Wip) continue;
                var p=Get(line.Item??"");
                if(line.Debit==A.Loss && release) p.Label="batchDiscard";
                p.Amount=p.Amount.GetValueOrDefault()+line.Amount;
                card.Total+=line.Amount;
            }
            // Same-account transfers retain only a combined memo cost. It
            // cannot be assigned to an individual source after the fact.
            if(!e.Missing && !e.InternalCost.HasValue)
                foreach(var p in card.Parts) if(!p.Amount.HasValue) p.Amount=0;
            if(e.InternalCost.HasValue)
            {
                card.Parts.Add(new Piece{Key="",Label="batchCarry",Amount=e.InternalCost});
                card.Total+=e.InternalCost.Value;
            }
            if(card.Parts.Count==0)
                card.Parts.Add(new Piece{Key=job,Label=release?"batchDiscard":"batchOpen",
                    Amount=card.Priced?(decimal?)card.Total:null});
            return card;
        }

        // Walk only this run of a job. Identical machine and bottle numbers
        // can recur. A gap, another completion, an unrelated use or a new
        // owner breaks the trail. Do not manufacture an allocation to make
        // an incomplete opening or a BASE estimate look like a traced job.
        internal List<(int Index,ProductionCard Card)> Inputs(Book book,int finish)
        {
            if(!Output || Phase=="batchBase" || Missing) return null;
            var rows=new List<(int Index,ProductionCard Card)>();
            decimal value=0;
            foreach(int i in book.PreviousMentions(Job,finish))
            {
                var part=Read(book.Journal[i]);
                if(part==null || part.Output || part.Job!=Job || part.Missing) break;
                if(part.Total>Total-value) return null;
                value+=part.Total;
                rows.Add((i,part));
                if(part.Bottle) break;
            }
            if(rows.Count==0 || value!=Total || book.Journal[rows[rows.Count-1].Index].Kind!=Kind.Start) return null;
            rows.Reverse();
            return rows;
        }
    }
}
