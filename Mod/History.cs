using System;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static void History()
        {
            var periods=new PeriodIndex(Book.First,Book.Day-1,v.HistoryUnit);
            Row();
            foreach(int unit in new[]{0,Period.Week,Period.Month})
            {
                Button(T(unit==0?"historyAll":unit==Period.Week?"historyWeek":"historyMonth"),()=>{
                    v.HistoryUnit=unit;
                    v.Offset=0;
                    Refresh();
                },153,unit==v.HistoryUnit,height:38);
            }
            RightLabel(Book.Day>Book.First?T("cutoff",Book.Day-1):T("noClose"),408,true);
            End();
            var display=PageIndices(periods.Count,5);
            if(periods.Count==0) return;
            Row();
            Compact(T("historyPeriod"),166,true);
            foreach(var key in new[]{"chartSales","chartGross","net","historyCash"})
            {
                Compact(T(key),169,true);
                ui.Last.text.alignment=TMPro.TextAlignmentOptions.MidlineRight;
                ui.Last.text.margin=new UnityEngine.Vector4(0,0,10,0);
            }
            End();
            Rule(884,2);
            foreach(int i in display)
            {
                var p=periods[i];
                var report=new Report(Book,p.From,p.To);
                bool month=p.Span==Period.Month;
                // Keep the real calendar stride even on a short week or month.
                // A link out of this page must not inherit the caller's stride.
                void Number(decimal value, Action trace)
                {
                    if(report.Days==0) Figure("—",169);
                    else { Amount(value,trace,169); ui.WithTooltip(T("trace")); }
                }
                Row(); Shade(month);
                Button(T(month?"monthly":"weekly",Period.Number(p.From,p.Span)),
                    ()=>Jump(p.From,p.Span,"statements"),166,height:36,enabled:report.Days>0);
                ui.WithTooltip(T("reviewBooks"));
                Number(report.Revenue,()=>Focus(new[]{A.Sales},report,"aSales",s=>s.Revenue,p.Span));
                Number(report.Gross,()=>Focus(new[]{A.Sales,A.Cost},report,"gross",s=>s.Gross,p.Span));
                Number(report.Profit,()=>Focus(ProbablyAccountant.Book.Income,report,"net",s=>s.Profit,p.Span));
                Number(report.Operating,()=>FlowJournal(report,Flow.Operating,p.Span));
                End();
                Row();
                Compact(Range(p.From,p.To),180);
                Compact(PeriodCaption(report,p.Span),215,true);
                AuditLink(report,p.Span,228);
                Button(T("journal"),()=>Jump(p.From,p.Span,"journal",true),120);
                Button(T("charts"),()=>Jump(p.From,p.Span,"charts"),112,enabled:report.Days>0);
                End();
                Rule(884,1);
            }
            Text(T(v.HistoryUnit==0?"historyTip":"historyTrace"),888);
        }
    }
}
