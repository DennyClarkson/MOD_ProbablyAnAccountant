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
            Check("positionCheck",r.PositionCheck,Accounts);
            Check("equityCheck",r.EquityCheck,Rights);
            Check("discrepancy",r.CashCheck,new[]{A.Cash},r.Unknown==0?(Flow?)null:Flow.Unclassified);
            Check("bridge",r.BridgeCheck,Accounts);
            if(r.StockDifference!=0)
            {
                Check("xStockDifference",r.StockDifference,new[]{A.Suspense});
                Check("xRemainingBridge",r.BridgeCheck-r.StockDifference,Accounts);
            }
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

        static string Reason(Entry e)
        {
            if(e.Kind==Kind.Gap) return T("explainGap");
            if(e.Kind==Kind.Seal) return T("explainSeal");
            if(e.Id.StartsWith("commissary.",StringComparison.Ordinal)) return T("explainStamp");
            if(e.Id.StartsWith("liquid.check",StringComparison.Ordinal)) return T("liquidReview");
            if(e.Id.StartsWith("water.",StringComparison.Ordinal) && e.Missing) return T("waterReview");
            if(e.Id.StartsWith("upgrade",StringComparison.Ordinal) && e.Missing) return T("improveReview");
            if(e.Id.StartsWith("repair.",StringComparison.Ordinal) && e.Missing) return T("repairReview");
            if(e.Id.StartsWith("theft.mismatch",StringComparison.Ordinal) ||
                e.Id.StartsWith("seizure.mismatch",StringComparison.Ordinal) ||
                e.Id.StartsWith("repo.mismatch",StringComparison.Ordinal) ||
                e.Id.StartsWith("trash.mismatch",StringComparison.Ordinal)) return T("removalReview");
            if(e.Id.StartsWith("front.clear.",StringComparison.Ordinal)) return T("explainFront");
            if(e.Id.StartsWith("afterhours.",StringComparison.Ordinal)) return T("explainOuting");
            if(e.Id.StartsWith("dismantle.",StringComparison.Ordinal)) return T("explainDismantle");
            if(e.Id.StartsWith("deconstruct.review#",StringComparison.Ordinal) ||
                e.Id.StartsWith("deconstruct.pending#",StringComparison.Ordinal)) return T("explainStrip");
            if(e.Id.StartsWith("recycle.orphan",StringComparison.Ordinal) ||
                e.Id.StartsWith("recycle.review#",StringComparison.Ordinal) ||
                e.Id.StartsWith("recycle.pending#",StringComparison.Ordinal)) return T("explainRecycle");
            if(e.Id.StartsWith("mortgage.",StringComparison.Ordinal)) return T("explainMortgage");
            if(e.Id.StartsWith("power.unmatched",StringComparison.Ordinal)) return T("explainPower");
            if(e.Kind==Kind.Adjust && e.Lines.Any(l=>l.Flow==Flow.Unclassified)) return T("explainCash");
            if(e.Kind==Kind.Base) return T("explainBase");
            if(e.Id.StartsWith("inventory.",StringComparison.Ordinal)) return T("explainStock");
            if(e.Id.StartsWith("print.",StringComparison.Ordinal) || e.Id.StartsWith("recipe.",StringComparison.Ordinal)
                || e.Id.StartsWith("wine.",StringComparison.Ordinal)) return T("explainInput");
            if(e.Kind==Kind.Opening) return T("explainOpening");
            return T("explainOther");
        }
    }
}
