using System;
using TMPro;
using UnityEngine;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        const int ArchivePeriod=170,ArchiveNet=158,ArchiveMoney=136,ArchiveCash=150;
        const int ArchiveEnd=TWidth-ArchivePeriod-ArchiveNet-2*ArchiveMoney-ArchiveCash;

        static void History()
        {
            var book=Book;
            int day=book.Day;
            var last=book.LastClose(day-1);
            string language=Language+T("indexDaily");
            var periods=new PeriodIndex(book.First,day-1,v.HistoryUnit);
            Row();
            foreach(int unit in new[]{0,Period.Week,Period.Month})
            {
                Button(T(unit==0?"historyAll":unit==Period.Week?"historyWeek":"historyMonth"),()=>{
                    if(v.HistoryUnit==unit) return;
                    v.HistoryUnit=unit;
                    v.Offset=0;
                    Refresh();
                },164,unit==v.HistoryUnit,height:38);
            }
            RightLabel(last!=null?T("cutoff",last.Seal.Day):T("noClose"),390,true);
            End();
            if(periods.Count==0)
            {
                Text(T("openingSleep"));
                Button(T("tToday"),()=>Jump(day,1,"tDaily"),234);
                return;
            }
            v.Offset=Math.Max(0,Math.Min(v.Offset,periods.Pages-1));
            RectTransform holder=null;
            bool Turn()
            {
                if(!holder || !ReferenceEquals(book,Book) || book.Day!=day ||
                    !ReferenceEquals(last,book.LastClose(day-1)) || language!=Language+T("indexDaily")) return false;
                var leaf=periods.Page(v.Offset);
                for(int slot=0;slot<leaf.Length;slot++)
                {
                    var p=periods[leaf.Start+slot];
                    DrawPeriod(holder,slot,new Report(book,p.From,p.To),p.Span);
                }
                while(usedRows>leaf.Length) records[--usedRows].Park();
                return true;
            }
            if(periods.Pages>1)
            {
                Row();
                PageControls(periods.Pages,Turn);
                End();
            }
            void Head(string key,int width,bool right=true)
            {
                TLabel(T(key),width,37,right);
                ui.Last.text.name="CSA.Band";
                ui.Last.text.fontStyle=FontStyles.Bold;
            }
            TRow();
            var band=ui.CurrentContainer.gameObject.AddComponent<UnityEngine.UI.Image>();
            band.raycastTarget=false;
            band.color=Paper.Sea;
            Head("historyPeriod",ArchivePeriod,false);
            Head("shopProfit",ArchiveNet);
            Head("shopSales",ArchiveMoney);
            Head("chartGross",ArchiveMoney);
            Head("historyCash",ArchiveCash);
            Head("historyDetail",ArchiveEnd);
            End();
            ui.BeginColumn(4,TextAnchor.UpperLeft);
            holder=ui.CurrentContainer;
            Turn();
            End();
            Rule(TWidth,1);
            Text(T(v.HistoryUnit==0?"historyTip":"historyTrace"),TWidth);
        }

        static string ArchiveResult(Report p)=>p.Days==0?"—":p.Profit==0?T("archiveEven"):
            T(p.Profit<0?"archiveLoss":"archiveGain",N(Math.Abs(p.Profit)));

        static void DrawPeriod(RectTransform holder,int slot,Report p,int span)
        {
            bool month=span==Period.Month, stripe=(slot&1)!=0;
            bool recorded=p.Days>0;
            string title=T(month?"monthly":"weekly",Period.Number(p.From,span));
            string dates=Range(p.RecordedFrom,p.To);
            string note=T(p.Gap || !recorded?"coverageGap":p.Provisional?"resultPending":p.Estimated?"estShort":"verified");
            if(!p.Gap && p.Days<span) note=T("archiveDays",p.Days)+" · "+note;
            string result=ArchiveResult(p);
            string hint=title+"   "+dates+"    "+result+"\n"+PeriodCaption(p,span)+
                (p.Gap?"":" · "+T(p.Provisional?"resultPending":p.Estimated?"estShort":"verified"))+
                "\n"+T(recorded?"historyTrace":"partialWarning");
            void Open()
            {
                if(recorded) Jump(p.From,span,"overview");
                else ReviewSpan(p.From,p.To,span);
            }
            RecordRow row;
            if(slot>=usedRows) row=OpenRow(TWidth,65,Open,hint,stripe,month,holder);
            else
            {
                row=records[slot];
                row.Replace(Open,hint,stripe,month);
            }
            row.Pair(title+"   ›",dates,ArchivePeriod,month?Paper.Sea:Paper.Ink);
            void AmountCell(string text,int width,Action action,bool net=false)
            {
                if(recorded) row.Target(width,action);
                Color32? ink=recorded?(net?(p.Profit<0?Paper.Rust:Paper.Sea):(Color32?)null):Paper.Secondary;
                row.Cell(recorded?text:"—",width,true,ink,gap:0,bold:net || month);
            }
            AmountCell(result,ArchiveNet,()=>ProfitJournal(p,"net",ProbablyAccountant.Book.Income,span),true);
            AmountCell(N(p.Revenue),ArchiveMoney,()=>ProfitJournal(p,"aSales",new[]{A.Sales},span));
            AmountCell(N(p.Gross),ArchiveMoney,()=>ProfitJournal(p,"gross",new[]{A.Sales,A.Cost},span));
            AmountCell(Signed(p.Operating),ArchiveCash,()=>FlowJournal(p,Flow.Operating,span));
            if(recorded) row.Target(ArchiveEnd,()=>Jump(p.From,span,"statements"));
            row.Pair(T(recorded?"statements":"review")+"   ›",note,ArchiveEnd,Paper.Sea,true,
                p.Gap || p.Provisional?Paper.Rust:Paper.Secondary);
            row.Show();
        }
    }
}
