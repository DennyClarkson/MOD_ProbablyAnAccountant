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

        static void ReceiptSources(Report day)
        {
            int stripe=0;
            foreach(var part in DayReceipt.Lines(Book,day))
            {
                string key=part.Accounts.Length>1?"slipOther":"a"+part.Accounts[0];
                string label=T(key);
                string detail=T("quietRun",part.Vouchers);
                if(part.Source>=0)
                {
                    var entry=Book.Journal[part.Source];
                    string name=ItemNames.Details(entry.Item,Book,part.Source);
                    detail=Summary(entry)+(string.IsNullOrEmpty(name)?"":"   "+name);
                }
                void Open()
                {
                    if(part.Source>=0) { Navigate("voucher",x=>x.Selected=part.Source); return; }
                    Navigate("journal",x=>{
                        x.From=x.To=day.To; x.Span=1; x.SealedOnly=true;
                        x.Activity=ActivityFilter.Activity; x.Focus=part.Accounts; x.Metric=key;
                    });
                }
                string amount=Signed(part.Amount);
                var item=OpenRow(TWidth,43,Open,label+"   "+amount+"\n"+detail+"\n"+T("seeItems"),(stripe++&1)!=0);
                item.Cell(label,230,gap:0,bold:true,size:20);
                item.Cell(ItemNames.Brief(detail,40)+"  ›",476,ink:Paper.Sea,gap:0,size:20);
                item.Cell(amount,200,true,gap:0,bold:true,size:21);
                item.Show();
            }
        }

        // Only yesterday's seal can supply this receipt.
        static void YesterdayRow(string target,bool receipt=false)
        {
            var last=Navigation.PreviousPeriod(Book,1);
            if(last==null) return;
            string name=T("openingYesterday",last.From);
            string status=last.Gap || last.Provisional || last.Missing || last.End[A.Suspense]!=0?
                T("resultPending"):last.Estimated?T("estShort"):"";
            string cash=T("openingCash",Signed(last.Activity[A.Cash]));
            string profit=T("openingResult",Signed(last.Profit));
            if(receipt)
            {
                int seal=Book.LastClose(last.To).Next-1;
                var summary=new ShopSummary(Book,last.From,last.To,last);
                string why=MainDifferences(summary);
                ui.AddSpace(8);
                Row();
                TLabel(name,322,44,accent:true);
                ui.Last.text.fontSizeMax=22;
                ui.Last.text.fontStyle=TMPro.FontStyles.Bold;
                TLabel(status,270,44,true);
                Button(T("daySlip")+"  "+VoucherId(seal)+"  ›",()=>Navigate("voucher",x=>x.Selected=seal),302,height:40);
                End();
                var totals=OpenRow(TWidth,50,()=>Navigate("overview",x=>{
                    x.From=x.To=last.From;x.Span=1;x.Explain=true;
                }),name+"  "+status+"\n"+cash+"  "+profit+"\n"+why,true);
                totals.Cell(cash,323,gap:0,bold:true,size:22);
                totals.Cell(profit,290,ink:last.Profit<0?Paper.Rust:Paper.Sea,gap:0,bold:true,size:22);
                totals.Cell(T("howCash")+"  ›",293,true,Paper.Sea,gap:0,bold:true);
                totals.Show();
                ReceiptSources(last);
                return;
            }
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
