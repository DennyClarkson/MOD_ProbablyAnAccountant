using System;
using System.Linq;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static bool OpeningPeriod=>Navigation.OpeningPeriod(v.From,v.To,v.Span,Book.First,Book.Day);
        static readonly A[] AfterGross=ProbablyAccountant.Book.Income.Where(a=>a!=A.Sales && a!=A.Cost).ToArray();

        // The live money strip and the previous close have independent dates.
        // Never inherit the current date when following a recap amount.
        static void OpeningDigest(ShopSummary s)
        {
            int today=Book.Day,span=v.Span;
            void Today()=>Jump(today,1,"preview");
            MoneyStrip(s,Today);
            if(s.Provisional) Compact(T("shopUncertain"),TWidth,true);
            else if(s.Estimated) Compact(T("previewEstimate"),TWidth);
            Row();
            Compact(T("openingToday",today),539);
            Button(T("howProfit"),Today,174,height:38);
            Button(T("tDaily"),()=>Jump(today,1,"tDaily"),181,height:38);
            End();
            RentReminder();
            ui.AddSpace(5);
            var last=Navigation.PreviousPeriod(Book,span);
            if(last==null)
            {
                FirstSteps();
                return;
            }
            string priorTitle=T(span==Period.Month?"openingMonth":"openingWeek");
            string scope=Range(last.RecordedFrom,last.To);
            string coverage=PeriodCaption(last,span);
            if(last.Provisional || last.Missing || last.End[A.Suspense]!=0) coverage+=" · "+T("resultPending");
            else if(last.Estimated) coverage+=" · "+T("estShort");
            TableStrip();
            ColumnLabel(span==Period.Month?"openingMonth":"openingWeek",212);
            TLabel(scope,346,32);
            ui.Last.text.name="CSA.Band";
            TLabel(coverage,336,32,true);
            ui.Last.text.name="CSA.Band";
            End();

            void Details(bool why=false)=>Navigate("overview",x=>{
                x.From=last.From; x.To=last.To; x.Span=span; x.Explain=why;
            });
            void Trace(string key,A[] accounts)=>Navigate("journal",x=>{
                x.From=last.From; x.To=last.To; x.Span=span; x.SealedOnly=true;
                x.Activity=ActivityFilter.Activity; x.Focus=accounts; x.Metric=key;
            });
            void Field(string key,decimal amount,A[] accounts,bool strong=false)
            {
                string label=T(key),figure=Signed(amount);
                void Open() { if(accounts==null) Details(true); else Trace(key,accounts); }
                var line=OpenRow(450,43,Open,priorTitle+"  "+scope+"\n"+label+"  "+figure+"\n"+
                    T(accounts==null?"howCash":"seeItems"),false,strong);
                line.Cell(label+"   ›",261,gap:0,bold:strong);
                line.Cell(figure,189,true,gap:0,bold:true);
                line.Show();
            }
            Row();
            Field("shopSales",last.Revenue,new[]{A.Sales});
            Field("shopSoldCost",-last.Cost,new[]{A.Cost});
            End();
            Row();
            Field("shopGross",last.Gross,new[]{A.Sales,A.Cost});
            Field("openingOther",last.Profit-last.Gross,AfterGross);
            End();
            Row();
            Field("net",last.Profit,ProbablyAccountant.Book.Income,true);
            Field("knownChange",last.Activity[A.Cash],null,true);
            End();
            Row();
            Button(T("openingReview"),()=>Details(),296,true,height:39);
            Button(T("howCash"),()=>Details(true),303,height:39);
            Button(T("statements"),()=>Jump(last.From,span,"statements"),295,height:39);
            End();
        }

        static void FirstSteps()
        {
            TableStrip();
            ColumnLabel("openingGuide",906);
            End();
            void Step(string key,string section,string target)
            {
                var line=OpenRow(TWidth,53,()=>Section(section),T(key)+"\n"+T(target),false);
                line.Cell(T(key),666,gap:0,wrap:true);
                line.Cell(T(target)+"  ›",240,true,Paper.Sea,gap:0,bold:true);
                line.Show();
            }
            Step("openingTrade","journal","navJournal");
            Step("openingStock","lots","navLots");
            Step("openingRent","premises","navRent");
            Compact(T("openingSleep"),TWidth);
        }

        // On a quiet morning the last trading day makes a more useful example
        // than a second link to the empty current week.
        static void YesterdayRow(string target)
        {
            var last=Navigation.PreviousPeriod(Book,1);
            if(last==null) return;
            string name=T("openingYesterday",last.From);
            string status=last.Gap || last.Provisional || last.Missing || last.End[A.Suspense]!=0?
                T("resultPending"):last.Estimated?T("estShort"):"";
            string cash=T("openingCash",Signed(last.Activity[A.Cash]));
            string profit=T("openingResult",Signed(last.Profit));
            var line=OpenRow(TWidth,42,()=>Jump(last.From,1,target),name+"  "+status+"\n"+cash+"  "+profit,true);
            line.Cell(name,238,gap:0,bold:true);
            line.Cell(cash,239,gap:0);
            line.Cell(profit,222,ink:last.Profit<0?Paper.Rust:Paper.Sea,gap:0,bold:true);
            line.Cell(status,82,gap:0);
            line.Cell(T("openingLook")+"  ›",125,true,Paper.Sea,gap:0,bold:true);
            line.Show();
        }
    }
}
