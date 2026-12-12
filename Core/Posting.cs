using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        static decimal Round(decimal x) => decimal.Round(x,2,MidpointRounding.AwayFromZero);
        public static readonly A[] Income = { A.Sales, A.Cost, A.Expense, A.Rent, A.Depreciation, A.Loss, A.Interest, A.Other };

        // Work on copies of the affected lots. If the adapter supplies invalid input,
        // neither the item ledger nor the general ledger is partially posted.
        sealed class Draft
        {
            readonly Book book;
            public readonly Entry E;
            readonly Dictionary<string,Lot> changed;
            readonly Entry meter;
            public Draft(Book book,string id,Kind kind,string item)
            {
                this.book=book;
                changed=new Dictionary<string,Lot>();
                E=new Entry { Id=id, Day=book.Day, Kind=kind, Item=item??"" };
            }
            // One recipe can draw power and then consume the same battery.
            // Share the staged lots, but keep each source's lines and flags.
            public Draft(Draft draw,string id,string item)
            {
                book=draw.book;
                changed=draw.changed;
                meter=draw.E;
                E=new Entry { Id=id, Day=book.Day, Kind=Kind.Start, Item=item };
            }
            public void Pair(A debit,A credit,decimal amount,Flow flow=Flow.None,string key="")
            {
                if (amount<0) { Pair(credit,debit,-amount,flow,key); return; }
                if (debit==credit)
                {
                    // The destination lot absorbs this amount. It is never a
                    // debit, a credit, or a cash flow on the control account.
                    if (E.CanTransfer && (amount>0 || !E.Missing))
                        E.InternalCost=E.InternalCost.GetValueOrDefault()+amount;
                    return;
                }
                if (amount==0) return;
                if (debit==A.Suspense || credit==A.Suspense) E.Missing=true;
                if (debit!=A.Cash && credit!=A.Cash) flow=Flow.None;
                else if(flow==Flow.None && E.Kind!=Kind.Opening) { flow=Flow.Unclassified; E.Missing=true; }
                E.Lines.Add(new Line{Debit=debit,Credit=credit,Amount=amount,Flow=flow,Item=key??""});
            }
            public Lot Get(string key)
            {
                if (changed.TryGetValue(key,out var lot)) return lot;
                if (!book.Lots.TryGetValue(key,out lot)) return null;
                return changed[key]=lot.Copy();
            }
            static void Check(Part p)
            {
                if (string.IsNullOrWhiteSpace(p.Key) || p.Qty<=0) throw new ArgumentException("Bad unit");
            }
            public Lot Add(Part p,decimal cost,decimal reserve=0,bool? basisEstimated=null)
            {
                Check(p);
                var lot=Get(p.Key);
                if(lot==null || lot.Qty==0)
                    changed[p.Key]=lot=new Lot{Type=p.Type??"",Account=p.Account};
                if(lot.Account!=p.Account || cost<reserve || reserve<0) throw new ArgumentException("Lot conflict");
                if(lot.Qty>0) lot.Shell=null;
                lot.Qty+=p.Qty; lot.Cost+=cost; lot.Reserve+=reserve;
                lot.Estimated|=basisEstimated??E.Estimated; lot.Missing|=E.Missing;
                return lot;
            }
            public decimal Take(Part p,A dest,out decimal allowance)
            {
                Check(p);
                var lot=Get(p.Key);
                allowance=0;
                decimal attached=p.RecyclerProgress.HasValue ? TakeRecycling(this,p,lot,dest) : 0;
                if(lot==null || lot.Qty==0) { E.Missing=true; return 0; }
                if(lot.Qty<p.Qty) E.Missing=true;
                decimal n=Math.Min(p.Qty,lot.Qty);
                decimal cost=n==lot.Qty?lot.Cost:Math.Min(lot.Cost,Round(lot.Cost*n/lot.Qty));
                // Bound both amounts so the remaining net cost is nonnegative.
                allowance=n==lot.Qty?lot.Reserve:Math.Max(cost-lot.Net,
                    Math.Min(Math.Min(lot.Reserve,cost),Round(lot.Reserve*n/lot.Qty)));
                E.Missing|=lot.Missing; E.Estimated|=lot.EstimatedBasis(allowance);
                lot.Shell=null;
                lot.Qty-=n; lot.Cost-=cost; lot.Reserve-=allowance;
                if (lot.Account==A.Equipment)
                    Pair(A.Accum,A.Equipment,allowance,Flow.None,p.Key);
                Pair(dest,lot.Account,cost-allowance,Flow.None,p.Key);
                return cost-allowance+attached;
            }
            public void Commit()
            {
                // Validate every balance before publishing any lot. Even an
                // overflowing second leg must leave the event retryable.
                var next=(decimal[])book.balances.Clone();
                void Apply(Entry entry)
                {
                    foreach(var l in entry.Lines)
                    {
                        next[(int)l.Debit]+=l.Amount;
                        next[(int)l.Credit]-=l.Amount;
                    }
                }
                if(meter!=null) Apply(meter);
                Apply(E);
                foreach(var kv in changed)
                    if(kv.Value.Qty==0) book.Lots.Remove(kv.Key); else book.Lots[kv.Key]=kv.Value;
                Array.Copy(next,book.balances,next.Length);
                if(meter!=null) Publish(meter);
                Publish(E);
            }
            void Publish(Entry entry)
            {
                book.ids.Add(entry.Id); book.Journal.Add(entry);
                book.IndexEntry(entry,book.Journal.Count);
            }
        }
        void Record(string id,Kind kind,string item,Action<Draft> post)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException(nameof(id));
            if (ids.Contains(id)) return;
            var d=new Draft(this,id,kind,item);
            post(d);
            d.Commit();
        }
        static string Detail(IEnumerable<Part> items) => string.Join(" · ",items.Select(p=>
            p.Key+" ×"+p.Qty.ToString(CultureInfo.InvariantCulture)));
        static void Allocate(Part[] parts,decimal total,Action<Part,decimal> use)
        {
            if (total<0 || parts.Length==0) throw new ArgumentException("Empty allocation");
            decimal[] weights=parts.Select(p=>p.Qty*p.AllocationWeight).ToArray();
            decimal rest=weights.Sum();
            for(int i=0;i<parts.Length;i++)
            {
                decimal share=(i==parts.Length-1)?total:Math.Min(total,Round(total*weights[i]/rest));
                use(parts[i],share);
                total-=share; rest-=weights[i];
            }
        }
        public void Opening(A account,decimal debit) =>
            Record(Id("opening"),Kind.Opening,"",d=>d.Pair(account,A.Capital,debit));
        public void Import(Part item,decimal? amount,bool estimate=true) =>
            Receive(Id("opening"),Kind.Opening,item,amount,estimate);
        public void Adjust(string id,Part item,decimal? amount) =>
            Receive(id,Kind.Adjust,item,amount,true);
        // No evidence of a payment or a gift. Show the BASE estimate in stock
        // without guessing a sale, income, or the cause of unrelated removals.
        public void BaseReceipt(string id,Part item,decimal? amount) =>
            Receive(id,Kind.Base,item,amount,true);
        public void Gift(string id,Part item) => Receive(id,Kind.Gift,item,0,false);
        void Receive(string id,Kind kind,Part item,decimal? amount,bool estimate)
        {
            Record(id,kind,Detail(new[]{item}),d=>{
                d.E.Estimated=estimate && amount.HasValue;
                d.E.Missing=!amount.HasValue || kind==Kind.Adjust;
                d.Add(item,amount??0);
                d.Pair(item.Account,kind==Kind.Adjust || kind==Kind.Base?A.Suspense:A.Capital,amount??0,Flow.None,item.Key);
            });
        }
        public void Buy(string id,decimal paid,params Part[] items) =>
            Record(id,Kind.Buy,Detail(items),d=>{
                d.E.Estimated=items.Length>1;
                Allocate(items,paid,(p,price)=>{
                    d.Add(p,price);
                    d.Pair(p.Account,A.Cash,price,p.Account==A.Equipment?Flow.Investing:Flow.Operating,p.Key);
                });
            });
        // Free papers that are explicitly outside stock can still pass
        // through the game's checkout. Keep the delivery searchable.
        internal void DeliverPaper(Part item,bool intel=false) =>
            Record(Id(intel?"information.paper":"paper.delivery"),Kind.Sell,Detail(new[]{item}),d=>{});
        public void Sell(string id,decimal received,params Part[] items) =>
            Record(id,Kind.Sell,Detail(items),d=>{
                d.E.Estimated=items.Length>1;
                if(items.Length==0) { d.E.Missing=true; d.Pair(A.Cash,A.Sales,received,Flow.Operating); return; }
                Allocate(items,received,(p,price)=>{
                    bool fixedAsset=(d.Get(p.Key)?.Account??p.Account)==A.Equipment;
                    d.Pair(A.Cash,fixedAsset?A.Other:A.Sales,price,fixedAsset?Flow.Investing:Flow.Operating,p.Key);
                    d.Take(p,fixedAsset?A.Other:A.Cost,out _);
                });
            });
        public void Use(string id,Part item,A expense) =>
            Record(id,Kind.Use,Detail(new[]{item}),d=>d.Take(item,expense,out _));
        public void Upgrade(string id,Part input,string key) =>
            Record(id,Kind.Move,Detail(new[]{input})+" → "+key,d=>{
                var target=d.Get(key);
                if(input.Key==key || target?.Account!=A.Equipment) throw new ArgumentException("Missing equipment");
                target.Cost+=d.Take(input,A.Equipment,out _);
                target.Missing|=d.E.Missing;
                target.Estimated|=d.E.Estimated;
            });
        public void Portion(string id,string key,decimal fraction) =>
            Record(id,Kind.Use,key,d=>{
                var l=d.Get(key);
                if(l==null || (l.Account!=A.Goods && l.Account!=A.Raw) || fraction<=0 || fraction>1)
                    throw new ArgumentException("Invalid fraction");
                decimal cost=Math.Min(l.Cost,Round(l.Cost*fraction));
                decimal reserve=Math.Max(cost-l.Net,Math.Min(Math.Min(l.Reserve,cost),Round(l.Reserve*fraction)));
                l.Shell=null;
                l.Cost-=cost; l.Reserve-=reserve; l.Estimated=d.E.Estimated=true;
                d.E.Missing=l.Missing;
                d.Pair(A.Cost,l.Account,cost-reserve,Flow.None,key);
            });
        public void Start(string id,string job,params Part[] inputs) =>
            CraftStart(id,job,inputs,Array.Empty<UseShare>(),false);
        public void Finish(string id,string job,params Part[] outputs) =>
            Record(id,Kind.Finish,job+" → "+Detail(outputs),d=>{
                var work=d.Get(job);
                // An unmatched input can leave a placeholder batch with no basis.
                // Keep confirmed zero-cost gifts and any actual cost already traced.
                bool unpriced=work?.Account==A.Wip && work.Missing && work.Net==0 && outputs.Length>0;
                if(work==null || work.Account!=A.Wip || unpriced)
                {
                    if(unpriced) work.Qty=0;
                    d.E.Kind=Kind.Base;
                    d.E.Estimated=true;
                    foreach(var p in outputs)
                    {
                        // Cost quality belongs to the lot. The balancing leg is
                        // unresolved even when a usable BASE amount is available.
                        // Partial recycler progress has quantity but no market BASE.
                        d.E.Missing=!p.UnitBase.HasValue;
                        decimal estimate=Round(p.UnitBase.GetValueOrDefault()*p.Qty);
                        d.Add(p,estimate);
                        d.Pair(p.Account,A.Suspense,estimate,Flow.None,p.Key);
                    }
                    d.E.Missing=true;
                    return;
                }
                d.E.Estimated=work.Estimated || outputs.Length>1;
                d.E.Missing=work.Missing;
                if(outputs.Length==0) { d.Take(new Part(job,job,work.Qty),A.Loss,out _); return; }
                decimal price=work.Net;
                work.Qty=0;
                Allocate(outputs,price,(p,cost)=>{
                    d.Add(p,cost);
                    d.Pair(p.Account,A.Wip,cost,Flow.None,p.Key);
                });
            });
        public void Power(string id,string job,decimal paid) =>
            Record(id,Kind.Power,job,d=>{
                if (paid<0) throw new ArgumentException();
                var w=job==null?null:d.Get(job);
                if(w!=null && w.Account==A.Wip) { w.Cost+=paid; d.Pair(A.Wip,A.Cash,paid,Flow.Operating,job); }
                else { d.E.Missing=job!=null; d.Pair(A.Expense,A.Cash,paid,Flow.Operating); }
            });
        // Some machines confirm production only after the measured draw was
        // expensed. Reclassify its original cost once, with no new energy or cash leg.
        internal bool ReclassifyPower(string job,Entry source)
        {
            if(source==null || source.Day!=Day || string.IsNullOrEmpty(job) ||
                !Lots.TryGetValue(job,out var work) || work.Account!=A.Wip) return false;
            bool Draw(string prefix) => source.Id.StartsWith(prefix+"#",StringComparison.Ordinal)
                || source.Id.StartsWith(prefix+"/",StringComparison.Ordinal);
            bool stored=source.Kind==Kind.Use && Draw("power.draw");
            if(!stored && !(source.Kind==Kind.Power && Draw("converter"))) return false;
            string id="power.batch/"+source.Id;
            if(ids.Contains(id) || !Entries(Day,Day).Contains(source) || source.Lines.Count>1) return false;
            var line=source.Lines.FirstOrDefault();
            if(line!=null && (line.Debit!=A.Expense || line.Credit!=(stored?A.Energy:A.Cash))) return false;
            Record(id,Kind.Move,job,d=>{
                d.E.Estimated=source.Estimated;
                d.E.Missing=source.Missing;
                var lot=d.Get(job);
                lot.Estimated|=source.Estimated;
                lot.Missing|=source.Missing;
                decimal cost=line?.Amount??0;
                lot.Cost+=cost;
                d.Pair(A.Wip,A.Expense,cost,Flow.None,job);
            });
            return true;
        }
        public void Move(string id,Part from,Part to)
        {
            if(from.Key==to.Key) return;
            bool credit=from.Key==CommissaryKey || to.Key==CommissaryKey;
            string detail=credit?Detail(new[]{from})+" → "+Detail(new[]{to}):Detail(new[]{from,to});
            Record(id,Kind.Move,detail,d=>{
                var source=d.Get(from.Key);
                decimal net=d.Take(from,to.Account,out decimal reserve);
                // Physical splits carry the original cost ceiling. Consumption into
                // production or an asset starts the new basis at net carrying value.
                if(source?.Account!=to.Account || to.Account==A.Equipment) reserve=0;
                // A same-account split carries the allowance separately. If
                // it reverses, the transferred original cost is still exact.
                d.Add(to,net+reserve,reserve,reserve>0?source.Estimated:(bool?)null);
            });
        }
        public void Post(string id,A debit,A credit,decimal amount,Flow flow=Flow.None,string item="") =>
            Record(id,Kind.Post,item,d=>d.Pair(debit,credit,amount,flow,item));
        public void Issue(string id,string item="") => Record(id,Kind.Issue,item,d=>d.E.Missing=true);
        public void Reconcile(decimal actual)
        {
            decimal delta=actual-Cash;
            if(delta!=0) Record(Id("cash"),Kind.Adjust,"",d=>d.Pair(A.Cash,A.Suspense,delta,Flow.Unclassified));
        }
        public void ReversePost(string source)
        {
            var original=Journal.Single(e=>e.Id==source && e.Kind==Kind.Post);
            Record("reverse/"+source,Kind.Reversal,source,d=>{
                foreach(var l in original.Lines) d.Pair(l.Credit,l.Debit,l.Amount,l.Flow,l.Item);
            });
        }
        public void ResumeAfterGap(int day)
        {
            if(day<=Day) throw new ArgumentException();
            int old=Day;
            Day=day;
            Record(Id("gap"),Kind.Gap,old+"–"+(day-1),d=>{
                foreach(A a in Enum.GetValues(typeof(A)))
                    if(a!=A.Capital) d.Pair(A.Capital,a,Balance(a));
                d.E.Missing=true;
            });
            Lots.Clear(); Nrv.Clear(); MachineJob.Clear();
        }
        public void Close(int day,decimal actual,bool impairment=false)
        {
            if (day<Day) return;
            if (day!=Day || day==int.MaxValue || ids.Contains("seal/"+day))
                throw new ArgumentException("Invalid close");
            Reconcile(actual);
            if(Impairment!=impairment)
                Record("policy/"+Day,Kind.Policy,"",d=>d.E.Impairment=impairment);
            Impairment=impairment;
            if(impairment) foreach(string key in Lots.Keys.OrderBy(k=>k,StringComparer.Ordinal).ToArray())
            {
                var l=Lots[key];
                // Equipment has no time-based wear in the game. Its cost stays
                // on the asset until disposal. Only stock is tested for NRV.
                if((l.Account==A.Goods || l.Account==A.Raw) && !l.Missing)
                {
                    if(!Nrv.TryGetValue(key,out decimal nrv)) { Issue("nrv/"+day+"/"+key,key); continue; }
                    decimal reserve=Math.Max(0,l.Cost-Math.Max(0,nrv));
                    if(reserve!=l.Reserve)
                        Record("nrv/"+Day+"/"+key,Kind.Impairment,key,d=>{
                            d.E.Estimated=true;
                            d.Pair(A.Loss,l.Account,reserve-l.Reserve,Flow.None,key);
                            var stock=d.Get(key);
                            stock.Reserve=reserve;
                            if(stock.Shell.HasValue) stock.Shell=RevalueShell(stock,stock.Shell.Value.Cost);
                        });
                }
            }
            if(day%Period.Month==0)
                Record("month/"+day,Kind.Transfer,"",d=>{
                    foreach(var a in Income) d.Pair(A.Retained,a,Balance(a));
                });
            Record("seal/"+day,Kind.Seal,"",d=>{
                d.E.Impairment=Impairment; d.E.Rate=Rate; d.E.Model=Dcf.CurrentModel;
                d.E.Missing=Lots.Values.Any(l=>l.Missing) || Balance(A.Suspense)!=0;
                d.E.Estimated=Lots.Values.Any(l=>l.HasEstimatedCost);
            });
            Day++;
            Nrv.Clear(); MachineJob.Clear();
            Journal[Journal.Count-1].Valuation=Dcf.Evaluate(this,day,Rate).Equity;
        }
    }
}
