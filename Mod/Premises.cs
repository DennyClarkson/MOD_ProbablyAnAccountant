using System;
using System.Linq;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static void OpenShop(int day,int span=Period.Week)
        {
            day=Math.Max(1,Math.Min(day,Book.Day));
            Navigate("premises",x=>{
                x.Span=span;
                x.From=Period.Start(day,span);
                x.To=day;
            });
        }

        static void ShopT(A account)
        {
            int from=v.From,to=v.To,span=v.Span;
            Navigate("tDaily",x=>{
                x.From=from; x.To=to; x.Span=span;
                x.SingleAccount=true; x.Account=Array.IndexOf(Accounts,account);
            });
        }

        // The header is printed on both the rent slip and its running journal.
        static void BoundBand(string[] labels,float[] widths,bool right=false)
        {
            Row();
            var strip=ui.CurrentContainer.gameObject.AddComponent<UnityEngine.UI.Image>();
            strip.raycastTarget=false;
            strip.color=Paper.Sea;
            for(int n=0;n<labels.Length;n++)
            {
                Compact("  "+T(labels[n])+"  ",widths[n]);
                ui.Last.SetPreferredSize(widths[n],32);
                var t=ui.Last.text;
                t.name="CSA.Band";
                t.fontStyle=TMPro.FontStyles.Bold;
                if(right || n>=2)
                {
                    t.alignment=TMPro.TextAlignmentOptions.MidlineRight;
                    t.margin=new UnityEngine.Vector4(0,0,9,0);
                }
            }
            End();
        }

        static void RentSlip(ShopTrace s)
        {
            BoundBand(new[]{"rentStart","rentCharge","rentPaid","rentEnd"},new[]{218f,218,218,218},true);
            Row(); Shade(true);
            foreach(var amount in new[]{s.Opening,s.Expense,s.Paid,s.Due})
            {
                Figure(N(amount),218,true);
                ui.Last.text.margin=new UnityEngine.Vector4(0,0,9,0);
                ui.Last.text.fontSizeMax=24;
                ui.Last.text.fontStyle=TMPro.FontStyles.Bold;
                ui.Last.SetPreferredSize(218,38);
            }
            End();
            if(s.Adjustment!=0) Text(T("rentImport",SignedAmount(s.Adjustment)),893,true);
        }
        static string SignedAmount(decimal money)=>(money>0?"+":"")+N(money);

        static void ShopVoucher(int index)
        {
            var e=Book.Journal[index];
            if(!ShopTrace.Relevant(e)) return;
            var s=new ShopTrace(Book,e.Day,e.Day,index+1);
            ui.AddSpace(6);
            Rule(890,1);
            Row();
            Text(T("rentUntil",VoucherId(index)),597,true);
            Button(T("shopWeek"),()=>OpenShop(e.Day),288);
            End();
            if(e.Kind==Kind.Rent || e.Kind==Kind.Grace || e.Kind==Kind.RentPayment ||
                e.Lines.Any(l=>l.Delta(A.RentDue)!=0))
            {
                RentSlip(s);
                if(!s.Gap && e.Kind==Kind.RentPayment) Text(T("rentSettlement"),890);
                else if(e.Kind==Kind.Grace) Text(T("rentGrace"),890);
            }
            else
            {
                Text(T("shopBalance",N(s.Property),N(s.Debt)),890,true);
                Text(T("shopLoanNote"),890);
            }
        }

        static bool CurrentTerms=>ReferenceEquals(Book,Main.Current) && !Main.Blocked &&
            PlayerStore.HasInstance && PlayerStore.Instance!=null && StoreStation.GetDayCounter()==Book.Day;

        static NightBudget TodayBudget(out RentPlan plan)
        {
            plan=null;
#if READER_QA
            if(fixture!=null)
            {
                var example=NightBudget.Read(Book,Book.Day,Book.Cash,v.Adjustment?0:v.Compare?17:(decimal?)null);
                if(!v.Raw) plan=example?.Rent(v.Dates?0:2,v.Advanced?12:111234.56m);
                return example;
            }
#endif
            if(!CurrentTerms) return null;
            var store=PlayerStore.Instance;
            var panel=EndOfDayUIManager.Instance;
            var night=NightBudget.Read(Book,Book.Day,Economy.Cash,ServiceQuote.Total(store,panel && panel.IsOpen));
            if(night!=null && !night.Settled && store.IsPayingRent())
                plan=night.Rent(store.GetRentDayCounter(),store.GetRentValue());
            return night;
        }

        // On payment day the game already exposes the NEXT rent amount but
        // the countdown stays at zero. Show the dated voucher until tomorrow.
        internal static string CurrentContract()
        {
            if(!CurrentTerms) return null;
            var store=PlayerStore.Instance;
            if(!store.IsPayingRent())
                return store.isPayingMortgage?T("mortgageStatus",store.mortgageWeekLeft,store.mortgageWeeklyPayment)
                    :T("ownedStatus");
            var today=new ShopTrace(Book,Book.Day,Book.Day);
            if(today.PaidToday) return T("rentSettledAt",N(today.Paid));
            if(today.GraceToday) return T("rentGrace");
            return T("rentStatus",store.rentValue,store.temporaryRent,store.GetRentDayCounter());
        }

        static string RentDate(RentPlan plan)=>plan.Days==0?T("rentToday"):T("day",plan.DueDay);

        static string Budget(decimal balance)=>T(balance<0?"planShort":"planLeft",N(Math.Abs(balance)));
        static string BudgetSource(NightBudget night)=>T(night.Quote==0?"planZeroSource":
            night.Quote.HasValue?"planQuote":"planAssume");
        static string BudgetDetail(NightBudget night,RentPlan plan)
        {
            if(!night.Rate.HasValue) return "";
            decimal bill=night.Rate.Value;
            if(bill==0) return T("planZero");
            if(plan==null) return T("planOnly",N(bill),Budget(night.AfterServices.Value));
            string end=Budget(plan.AfterNight.Value);
            return plan.Days==0?T("planTonight",N(bill),end):
                T("planNights",plan.Days,N(bill),N(bill*plan.Days),Budget(plan.AtPayment.Value),end);
        }

        static string RentSummary(RentPlan plan)=>T(plan.AfterRent<0?"rentShort":"rentNext",
            RentDate(plan),N(plan.Quote),N(plan.Cash),N(Math.Abs(plan.AfterRent)));

        // The landlord is paid before that night's services. Put both figures
        // on the front page, even when the payment alone would be affordable.
        static void Invoices(NightBudget night)=>Navigate("journal",x=>{
            x.From=x.To=night.Day-1; x.Span=1; x.Activity=ActivityFilter.Paid;
            x.Services=true; x.SealedOnly=true;
        });

        static void RentReminder(bool showTonight=false)
        {
            if(v.To!=Book.Day) return;
            var night=TodayBudget(out var plan);
            if(night==null || plan==null && !night.Rate.HasValue) return;
            if(plan!=null && plan.Days>0 && night.Rate>0 && (showTonight || night.AfterServices<0))
            {
                string tonight=BudgetDetail(night,null);
                bool receipts=night.LastBill.HasValue && !night.Quote.HasValue;
                void Open() { if(receipts) Invoices(night); else OpenShop(night.Day); }
                var bill=OpenRow(TWidth,39,Open,tonight+"\n"+BudgetSource(night),false);
                bill.Cell(tonight,TWidth-178,ink:night.AfterServices<0?Paper.Rust:Paper.Ink,gap:0,bold:true);
                bill.Cell(T(receipts?"planInvoices":"planDetails")+"  ›",178,true,Paper.Sea,gap:0,bold:true);
                bill.Show();
            }
            string tip=plan==null?"":RentSummary(plan)+"\n";
            tip+=night.Rate.HasValue?BudgetDetail(night,plan)+"\n"+BudgetSource(night):
                T(night.NoServicePayment?"planNoPayment":"rentReminderHint");
            Row();
            var line=OpenRow(TWidth,39,()=>OpenShop(Book.Day),tip,true);
            const int link=160;
            if(plan==null)
            {
                line.Cell(BudgetDetail(night,null),TWidth-link,ink:night.AfterServices<0?Paper.Rust:Paper.Ink,gap:0,bold:true);
            }
            else if(night.Quote==0)
            {
                line.Cell(T("planWhen",RentDate(plan),N(plan.Quote)),260,gap:0,bold:true);
                line.Cell(T("planZero"),228,gap:0);
                line.Cell(T("planPay",Budget(plan.AfterRent)),TWidth-link-488,
                    ink:plan.AfterRent<0?Paper.Rust:Paper.Sea,gap:0,bold:true);
            }
            else if(night.Rate.HasValue)
            {
                decimal at=plan.AtPayment.Value,end=plan.AfterNight.Value;
                line.Cell(T("planWhen",RentDate(plan),N(plan.Quote)),260,gap:0,bold:true);
                line.Cell(T("planPay",Budget(at)),228,ink:at<0?Paper.Rust:Paper.Ink,gap:0,bold:true);
                line.Cell(T("planEnd",Budget(end)),TWidth-link-488,ink:end<0?Paper.Rust:Paper.Sea,gap:0,bold:true);
            }
            else
            {
                string text=T(plan.AfterRent<0?"upcomingShort":"upcomingDue",RentDate(plan),N(plan.Quote),N(Math.Abs(plan.AfterRent)));
                line.Cell(text,TWidth-link,ink:plan.AfterRent<0?Paper.Rust:Paper.Ink,gap:0,bold:true);
            }
            line.Cell(T(plan==null?"planDetails":"viewLease")+"  ›",link,true,Paper.Sea,gap:0,bold:true);
            line.Show();
            End();
        }

        static void ShowPlan(NightBudget night,RentPlan plan)
        {
            if(plan!=null)
            {
                Text(RentSummary(plan),890,true);
                if(plan.AfterRent<0) ui.Last.text.name="CSA.Warning";
            }
            if(night==null) return;
            if(!night.Rate.HasValue)
            {
                if(night.NoServicePayment) Compact(T("planNoPayment"),890);
                return;
            }
            string detail=BudgetDetail(night,plan);
            bool shortfall=night.Rate>0 && (plan?.AfterNight??night.AfterServices)<0;
            if(night.LastBill.HasValue)
            {
                Row();
                var line=OpenRow(890,42,()=>Invoices(night),detail+"\n"+BudgetSource(night),true);
                line.Cell(detail,710,ink:shortfall?Paper.Rust:Paper.Ink,gap:0,bold:true,wrap:true);
                line.Cell(T("planInvoices")+"  ›",180,true,Paper.Sea,gap:0,bold:true);
                line.Show();
                End();
            }
            else
            {
                Compact(detail,890,true);
                if(shortfall) ui.Last.text.name="CSA.Warning";
            }
            Compact(BudgetSource(night),890);
        }

        static void LiveQuote(ShopTrace s)
        {
            if(v.To!=Book.Day) return;
            var night=TodayBudget(out var plan);
#if READER_QA
            if(fixture!=null) { ShowPlan(night,plan);return; }
#endif
            if(!CurrentTerms) return;
            var store=PlayerStore.Instance;
            if(!store.IsPayingRent() || s.PaidToday || s.GraceToday)
                Text(CurrentContract(),890,true);
            ShowPlan(night,plan);
            if(plan!=null && store.temporaryRent>0)
                Compact(T("rentStatus",store.rentValue,store.temporaryRent,plan.Days),890);
        }

        static void Premises()
        {
            var s=new ShopTrace(Book,v.From,v.To);
            LiveQuote(s);
            RentSlip(s);
            if(s.Uncertain) Text(T("shopReview"),890,true);
            bool owns=s.Property!=0 || s.Debt!=0 || s.Funding!=0 || s.Principal!=0 ||
                s.Interest!=0 || s.Outlay!=0;
            if(owns)
            {
                Text(T("shopBalance",N(s.Property),N(s.Debt)),890,true);
                Text(T("shopMoney",N(s.Outlay),N(s.Funding),N(s.Principal),N(s.Interest)),890);
            }
            Row();
            foreach(var a in owns?new[]{A.RentDue,A.Rent,A.Shop,A.Debt,A.Interest}:new[]{A.RentDue,A.Rent,A.Cash})
            {
                Button(T("a"+a),()=>ShopT(a),owns?173:292);
                Hint(T("tView"));
            }
            End();
            if(s.Rows.Count==0)
            {
                Text(T("shopNoRows"),890);
                if(v.Span==Period.Week && Sibling(-1)>0)
                {
                    int last=v.From-1;
                    var recent=new ShopTrace(Book,last-Period.Week+1,last);
                    ui.AddSpace(12);
                    Row();
                    Button(T("shopPrior"),()=>OpenShop(last),244);
                    Compact(Range(last-Period.Week+1,last)+(recent.Gap?" · "+T("coverageGap"):
                        recent.Uncertain?" · "+T("missingShort"):""),635,true);
                    End();
                    RentSlip(recent);
                }
                return;
            }
            var rows=PageIndices(s.Rows.Count,7);
            BoundBand(new[]{"shopEntry","shopWhat","rentCharge","shopCash","rentAfter"},new[]{188f,233,143,147,155});
            foreach(int n in rows)
            {
                var x=s.Rows[n];
                var e=Book.Journal[x.Index];
                void Show()=>Navigate("voucher",q=>q.Selected=x.Index);
                Row(); if((n&1)==1) Shade(false);
                Link(T("day",e.Day)+"  "+VoucherId(x.Index),Show,188);
                string name=Summary(e);
                Link(name,Show,233);
                Hint(name+"  "+Status(e));
                Figure(x.Expense==0?"—":N(x.Expense),143);
                decimal settled=x.Paid+x.Outlay+x.Principal+x.Interest;
                Figure(settled==0?"—":N(settled),147);
                Figure(N(x.Due),155,true);
                ui.Last.text.margin=new UnityEngine.Vector4(0,0,9,0);
                End();
            }
            Rule(890,1);
            Text(T("shopFoot"),890);
            if(owns) Text(T("shopLoanNote"),890);
        }
    }
}
