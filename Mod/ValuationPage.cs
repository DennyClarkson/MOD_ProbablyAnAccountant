using System;
using static ProbablyAccountant.AnalysisFormat;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        // A valuation uses the end of the selection. Its full-week sample
        // and the optional partial week can extend beyond the page dates.
        static void ValuationPage(int cutoff)
        {
            var seal=Book.IsClosed(cutoff)?Book.LastClose(cutoff).Seal:null;
            var d=Dcf.AtClose(Book,seal);
            if(v.Sheet==1 && d?.Equity.HasValue==true)
            {
                Button("‹ "+T("quoteBack"),()=>{
                    var previous=Back.Count>0?Back.Peek():null;
                    if(previous?.Page=="valuation" && previous.Sheet==0 && previous.From==v.From &&
                       previous.To==v.To && previous.Span==v.Span) {v=Back.Pop(); Render();return;}
                    v.Sheet=0; Refresh();
                },293);
                AnalysisPages.ValuationDetails(ui,seal,d,v.Selected>=0 && v.Selected<=2?v.Selected:1,
                    (start,end)=>ReviewSpan(start,end,end-start+1));
                return;
            }
            bool priced=d?.Equity.HasValue==true;
            int latest=Book.LastClose(Book.Day-1)?.Seal.Day??0;
            string why=Dcf.Status(Book.First,cutoff,seal,d);
            Row();
            TLabel(T(seal?.Valuation.HasValue==true?"quoteTitle":"quoteNone"),348,40,accent:true);
            ui.Last.text.fontStyle=TMPro.FontStyles.Bold;
            ui.Last.text.fontSize=ui.Last.text.fontSizeMax=22;
            if(seal!=null)
                RightLabel(T("apSnapshot",cutoff,seal.Model,T("apUnitpct",Number(seal.Rate*100))),552);
            End();
            if(priced) PricedShop(d);
            else
            {
                if(seal?.Valuation.HasValue==true) Text(T("apValue",N(seal.Valuation.Value)),TWidth,true);
                Text(T(why),TWidth);
                if(why=="dcfHistory")
                {
                    int first=Dcf.EarliestClose(Book.First);
                    Text(T("quoteFirst",Book.First,first,first-Math.Max(Book.First-1,cutoff)),TWidth,true);
                    if(Book.IsClosed(first))
                        Button(T("quoteThen",first),()=>Jump(first,1,"valuation"),318);
                    else Button(T("tToday"),()=>Jump(Book.Day,1,"tDaily"),318);
                }
                else if(why=="dcfMissingClose" || d?.BlockFrom>0)
                {
                    int start=d?.BlockFrom>0?d.BlockFrom:cutoff;
                    int end=d?.BlockTo>0?d.BlockTo:cutoff;
                    Button(T("quoteInspect",Range(start,end)),()=>ReviewSpan(start,end,end-start+1),504);
                }
                else if(why=="dcfInvestLow")
                    Text(T("quoteSpend",Number(d.EBIT),Number(d.NetInvestment)),TWidth,true);
                else if(why=="dcfRate")
                    Button(T("helpAdvanced"),()=>Navigate("notes",x=>x.Sheet=3),315);
            }
            if(d!=null && d.From>0 && d.From<=d.To)
            {
                if(d.Weeks>0)
                {
                    string sentence=d.Free<0?"quoteShort":d.Free==0?"quoteEven":"quoteTotals";
                    Text(T(sentence,d.Weeks,Reading(d.Sales),Reading(Math.Abs(d.Free))),TWidth,true);
                }
                WeekEvidence(d,seal.Model);
                if(cutoff>d.To)
                {
                    Text(T(priced?"quotePartial":"quoteOutside",Range(d.To+1,cutoff))+
                        (d.PartialEstimated?"   "+T("apCutoffEstimate"):""),TWidth);
                }
                if(seal.Model<Dcf.CurrentModel) Text(T("historicCheck"),TWidth);
            }
            if(!priced && (d==null || d.From<1 || d.To<d.From) && latest<=cutoff) return;
            Row();
            if(priced)
            {
                Button(T("quoteForecast"),()=>Navigate("charts",x=>x.Chart=Charts.ProjectionChart),298);
                // Open up to four weeks of prices, ending on this snapshot.
                Button(T("chartHistory"),()=>QuoteHistory(Charts.ValueHistory,
                    Math.Max(cutoff-Period.Month+1,Book.First),cutoff,false),298);
            }
            else if(d!=null && d.From>0 && d.To>=d.From)
                Button(T("quoteWeeks"),()=>QuoteHistory(Charts.FreeHistory,d.From,d.To,true),298);
            if(latest>cutoff)
                Button(T("quoteLatest",latest),()=>Jump(latest,1,"valuation"),298);
            else if(priced)
                Button(T("quoteBase"),()=>Navigate("valuation",x=>{ x.Sheet=1; x.Selected=1; }),298);
            End();
        }

        static void QuoteHistory(int chart,int from,int to,bool weekly)
        {
            Navigate("charts",x=>{
                x.From=from; x.To=to; x.Span=to-from+1;
                x.Chart=chart; x.Weekly=weekly;
            });
        }

        static void PricedShop(Dcf d)
        {
            Row();
            for(int i=0;i<d.Cases.Length;i++)
            {
                int chosen=i;
                string title=T("apScenario"+i);
                decimal amount=d.Cases[i].Equity;
                void Open()=>Navigate("valuation",x=>{x.Sheet=1;x.Selected=chosen;});
                var line=OpenRow(298,67,Open,title+"   "+Number(amount)+"\n"+T("quoteHow"),false);
                line.Metric(title,Reading(amount),amount<0?Paper.Rust:Paper.Sea,i==1);
            }
            End();
            Text(T("quoteExplain"),TWidth);
            if(d.Equity<0) Text(T("quoteBelow"),TWidth,true);
        }

        static void WeekEvidence(Dcf d,int version)
        {
            TableStrip();
            ColumnLabel("quoteWeek",206);
            ColumnLabel("shopSales",189,true);
            ColumnLabel("chartFree",207,true);
            ColumnLabel("quality",157);
            ColumnLabel("quoteCheck",123);
            End();
            int i=0;
            foreach(var p in d.ActualWeeks(Book))
            {
                bool ok=p.Complete;
                string dates=Range(p.From,p.To);
                void Check()=>ReviewSpan(p.From,p.To,Period.Week);
                void Results()
                {
                    if(ok) Jump(p.From,Period.Week,"overview");
                    else Check();
                }
                // Version 1 treated asset refunds differently. Keep that
                // historical figure here, with a link to its source records.
                void CashFlow()
                {
                    if(version==1) {Check();return;}
                    Navigate("statements",x=>{
                        x.From=p.From; x.To=p.To; x.Span=Period.Week; x.Sheet=3;
                    });
                }
                string quality=T(!ok?"coverageGap":p.Provisional?"resultPending":
                    p.Estimated?"estShort":"verified");
                var row=OpenRow(TWidth,39,Results,dates+"   "+quality+"\n"+
                    T(!ok?"partialWarning":version==1?"historicCheck":"quoteHint"),(i++&1)!=0);
                row.Cell(dates+"   ›",206,ink:Paper.Sea,bold:true);
                if(ok) row.Target(189,()=>ProfitJournal(p,"aSales",new[]{A.Sales},Period.Week));
                row.Cell(ok?Reading(p.Revenue):"—",189,true);
                if(ok) row.Target(207,CashFlow);
                row.Cell(ok?Reading(p.Free):"—",207,true,bold:true);
                row.Target(286,Check);
                row.Cell(quality,157,ink:!ok || p.Provisional?Paper.Rust:Paper.Secondary);
                row.Cell(T("quoteSee")+"   ›",123,ink:Paper.Sea);
                row.Show();
            }
            Text(T("quoteFree"),TWidth);
        }
    }
}
