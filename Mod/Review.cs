using System;
using System.Linq;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static string PeriodCaption(Report p,int span)
        {
            if(p.Gap) return T("daysMissing",p.Days,p.To-p.RecordedFrom+1);
            if(p.Days==0) return T("noClose");
            if(p.StartsLate) return T("recordedDays",p.Days);
            if(p.Days<span && (span==Period.Week || span==Period.Month))
                return T(span==Period.Week?"weekProgress":"monthProgress",p.Days,span);
            return T(p.Days==1?"closedOne":"full");
        }

        static void ReviewSpan(int from,int to,int span)
        {
            Navigate("review",x=>{x.From=from;x.To=to;x.Span=span;});
        }

        static void AuditLink(Report p,int span,int width)
        {
            bool good=p.Balanced && p.BridgeCheck==0;
            string label=T(p.Days==0?"noClose":p.Gap?"coverageGap":good?"verified":
                p.CashCheck==0?"cashAgrees":"cashVariance");
            if(p.Estimated && good) label+=" · "+T("estShort");
            if(v.Page=="premises") label=T("shopPeriodStatus",label);
            Button(label,()=>ReviewSpan(p.From,p.To,span),width,height:33);
            ui.Last.button.name=good?"CSA.Good":"CSA.Alert";
            Hint(T("openChecks")+"\n"+T("autoFigures",N(p.CashCheck),N(-p.End[A.Suspense])));
        }

        static void OpenSources(int quality,int start)
        {
            int to=r.To,span=v.Span;
            Navigate("journal",x=>{
                x.Quality=quality; x.From=start; x.To=to; x.SealedOnly=true;
                x.Matched=x.Full?0:to-start+1;
                x.Span=start==r.From?span:to-start+1;
            });
        }

        static void Review()
        {
            var index=new Reconciliation(Book,r.From,r.To);
            bool ok=r.Balanced && r.BridgeCheck==0;
            Row();
            Text(T(ok?"reviewClear":"reviewWhy"),640,true);
            ui.Last.text.fontSize=22;
            Button(T("reviewBooks"),()=>Navigate("statements"),225);
            End();
            if(r.Days>0)
            {
                Text(T("autoCash",N(r.Opening[A.Cash]),N(r.Cash-r.Opening[A.Cash]),N(r.Cash)),895,true);
                Text(T("autoFigures",N(r.CashCheck),N(-r.End[A.Suspense])),895);
                if(r.StockDifference!=0) Text(T("autoStock",N(r.StockDifference)),895);
                if(r.PartiallyCostedSales>0) Text(T("autoPartial",r.PartiallyCostedSales),895);
                if(r.UncostedSales>0) Text(T("autoSales",r.UncostedSales),895,true);
            }
            if(index.FirstMissing!=0)
                Text(T("reviewGap",Range(index.FirstMissing,index.LastMissing)),895,true);
            if(r.GapCash!=0 || r.GapEquity!=0)
            {
                Text(T("restartChanges",N(r.GapCash),N(r.GapEquity)),890,true);
                Button(T("restartTrace"),()=>Navigate("journal",x=>{
                    x.From=r.From;x.To=r.To;x.Span=v.Span;
                    x.SealedOnly=true; x.Type=Array.IndexOf(Kinds,Kind.Gap)+1;
                }),285);
            }
            if(r.CountedBalance!=0) Text(T("reviewDetail",N(r.CountedBalance),N(r.OtherDifference)),895);
            if(r.End[A.Suspense]!=0)
            {
                Row();
                Text(T("reviewSuspense",T(r.End[A.Suspense]<0?"credit":"debit"),N(Math.Abs(r.End[A.Suspense]))),640,true);
                Button(T("tView"),()=>Navigate("tDaily",x=>{
                    x.From=Book.First;x.To=r.To;x.Span=r.To-Book.First+1;
                    x.SingleAccount=true; x.Account=Array.IndexOf(Accounts,A.Suspense);
                }),225);
                End();
            }
            if(index.FirstUnclearSeal.HasValue)
                Text(T("reviewCarried",index.FirstUnclearSeal.Value),895);
            if(index.Issues.Count==0 && (index.FirstUnclearSeal.HasValue || r.End[A.Suspense]!=0) && r.From>Book.First)
                Button(T("reviewEarlier"),()=>OpenSources(Reconciliation.Unresolved,Book.First),365);
            Row();
            void Show(string key,int count,int mode)
            {
                Button(T(key,count),()=>OpenSources(mode,r.From),289,enabled:count!=0);
            }
            Show("reviewIssues",index.Issues.Count,Reconciliation.Unresolved);
            Show("reviewEstimates",index.Estimates.Count,Reconciliation.Estimated);
            Show("reviewCorrections",index.Corrections.Count,Reconciliation.Corrected);
            End();
            if(index.Issues.Count>0)
            {
                var groups=index.Issues.GroupBy(i=>Reconciliation.Category(Book.Journal[i]))
                    .OrderBy(g=>g.Key).ToArray();
                int width=Math.Min(212,(888-6*(groups.Length-1))/groups.Length);
                Row();
                foreach(var group in groups)
                {
                    int type=group.Key;
                    Button(T(Reconciliation.Filters[type])+"  "+group.Count(),()=>OpenSources(type,r.From),width);
                }
                End();
                Text(T("reviewCounts"),895);
            }
            Text(T("reviewFlags"),895);
            if(r.Estimated && index.Estimates.Count==0 && r.From>Book.First)
                Button(T("reviewOlderEst"),()=>OpenSources(Reconciliation.Estimated,Book.First),365);
            Rule(889,2);
            void Check(string key,decimal value,A[] accounts,Flow? flow=null)
            {
                Row();
                if(value!=0) Shade(true);
                Text(T(key),480,value!=0);
                Figure(N(value),154,true);
                Button(T("trace"),()=>{
                    if(flow.HasValue) FlowJournal(r,flow.Value);
                    else Focus(accounts);
                },225);
                End();
            }
            if(r.CountedBalance!=0) Check("remainingPosition",r.RemainingPosition,Accounts);
            else Check("positionCheck",r.PositionCheck,Accounts);
            Check("equityCheck",r.EquityCheck,Rights);
            Check("discrepancy",r.CashCheck,new[]{A.Cash},r.Unknown==0?(Flow?)null:Flow.Unclassified);
            if(r.StockDifference!=0) Check("xRemainingBridge",r.RemainingBridge,Accounts);
            else Check("bridge",r.BridgeCheck,Accounts);
            Rule(889,1);
            if(index.Issues.Count!=0)
            {
                Text(T("reviewLatest"),900,true);
                foreach(int i in index.Issues.AsEnumerable().Reverse().Take(4))
                {
                    var e=Book.Journal[i];
                    Row();
                    Button(VoucherId(i),()=>Navigate("voucher",x=>x.Selected=i),110);
                    Text(T("day",e.Day),96);Text(Summary(e),243,true);
                    Text(Reason(e),413);
                    End();
                }
            }
            else if(ok) Text(T("reviewExact"),896);
        }

        static string Reason(Entry e)=>T(Reconciliation.Reason(e));
    }
}
