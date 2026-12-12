using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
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

        static string RentDate(RentPlan plan)=>plan.Days==0?T("rentToday"):T("day",plan.DueDay);
        static string Budget(decimal balance)=>T(balance<0?"planShort":"planLeft",N(Math.Abs(balance)));
        static string BudgetSource(NightBudget night)=>T(night.Quote==0?"planZeroSource":
            night.Quote.HasValue?"planQuote":"planAssume");
        static string RentSummary(RentPlan plan)=>T(plan.AfterRent<0?"rentShort":"rentNext",
            RentDate(plan),N(plan.Quote),N(plan.Cash),N(Math.Abs(plan.AfterRent)));

        // Show tonight on its own. A closing quote applies before the next
        // visit only when rent is due later. Never pre-post a forecast.
        static string TonightText(NightBudget night,RentPlan plan)
        {
            if(!night.Rate.HasValue) return "";
            if(night.Rate==0) return T("planZero");
            string amount=N(night.Rate.Value);
            string after=Budget((plan?.Tonight??night.AfterServices).Value);
            bool quote=night.Quote.HasValue;
            if(plan!=null && plan.Days==0) return T(quote?"planTonight":"planDueEstimate",amount,after);
            return T(quote?"planOnly":"planByLast",amount,after);
        }

        static string FutureNights(NightBudget night,RentPlan plan)
        {
            if(plan==null || plan.Days==0 || !night.Rate.HasValue || night.Rate==0) return "";
            decimal bill=night.Rate.Value;
            return T("planNights",plan.Days,N(bill),N(bill*plan.Days),
                Budget(plan.AtPayment.Value),Budget(plan.AfterNight.Value));
        }

        static string BudgetDetail(NightBudget night,RentPlan plan)
        {
            string extra=FutureNights(night,plan);
            return TonightText(night,plan)+(extra==""?"":"  "+extra);
        }

        static void Invoices(NightBudget night)=>Navigate("journal",x=>{
            x.From=x.To=night.Day-1; x.Span=1; x.Activity=ActivityFilter.Paid;
            x.Services=true; x.SealedOnly=true;
        });

        // Fixed amounts in the red book are independent questions. Show a
        // future basket only in the tooltip, lease page and export.
        static void RentReminder()
        {
            if(v.To!=Book.Day) return;
            var night=TodayBudget(out var plan);
            if(night==null) return;
            if(plan!=null)
            {
                string text=T(plan.AfterRent<0?"upcomingShort":"upcomingDue",
                    RentDate(plan),N(plan.Quote),N(Math.Abs(plan.AfterRent)));
                string detail=FutureNights(night,plan);
                var line=OpenRow(TWidth,39,()=>OpenShop(night.Day),
                    RentSummary(plan)+"\n"+(detail==""?T("rentReminderHint"):detail+"\n"+BudgetSource(night)),true);
                line.Cell(text,TWidth-160,ink:plan.AfterRent<0?Paper.Rust:Paper.Sea,gap:0,bold:true);
                line.Cell(T("viewLease")+"  ›",160,true,Paper.Sea,gap:0,bold:true);
                line.Show();
            }
            else if(night.Settled)
            {
                var entry=Book.Journal[night.Settlement];
                string label=entry.Kind==Kind.Grace?T("rentGrace"):T("rentSettledAt",N(-entry.Lines.Sum(l=>l.Delta(A.Cash))));
                var line=OpenRow(TWidth,39,()=>Navigate("voucher",x=>x.Selected=night.Settlement),
                    label+"\n"+T("seeItems"),true);
                line.Cell(label,TWidth-160,gap:0,bold:true);
                line.Cell(VoucherId(night.Settlement)+"  ›",160,true,Paper.Sea,gap:0,bold:true);
                line.Show();
            }
            ServiceLine(night,plan,false);
        }

        static void ServiceLine(NightBudget night,RentPlan plan,bool inside)
        {
            if(!night.Rate.HasValue) return;
            string label=TonightText(night,plan);
            bool receipts=night.LastBill.HasValue && (inside || !night.Quote.HasValue);
            bool low=night.Rate>0 && (plan?.Tonight??night.AfterServices)<0;
            if(inside && !receipts)
            {
                Compact(label,890,true);
                if(low) ui.Last.text.name="CSA.Warning";
                return;
            }
            void Open() { if(receipts) Invoices(night); else OpenShop(night.Day); }
            int width=inside?890:TWidth;
            var bill=OpenRow(width,39,Open,label+"\n"+BudgetSource(night),inside);
            bill.Cell(label,width-176,ink:low?Paper.Rust:Paper.Ink,gap:0,bold:true);
            bill.Cell(T(receipts?"planInvoices":"planDetails")+"  ›",176,true,Paper.Sea,gap:0,bold:true);
            bill.Show();
        }

        static void Coverage(RentPlan plan)
        {
            // A bounded, non-interactive ink rule. Colour is supplemental.
            // The labelled amount always gives the exact surplus or shortage.
            Rule(890,8);
            var track=ui.CurrentContainer.GetChild(ui.CurrentContainer.childCount-1);
            track.name="CSA.RentTrack";
            track.GetComponent<Image>().color=new Color32(134,81,52,63);
            var bar=new GameObject("CSA.RentCash",typeof(RectTransform),typeof(Image));
            bar.layer=track.gameObject.layer;
            var rect=(RectTransform)bar.transform;
            rect.SetParent(track,false);
            rect.anchorMin=Vector2.zero;
            rect.anchorMax=new Vector2((float)plan.Covered,1);
            rect.offsetMin=rect.offsetMax=Vector2.zero;
            var ink=bar.GetComponent<Image>();
            ink.raycastTarget=false;
            ink.color=Paper.Sea;
        }

        static bool GraceOption(RentPlan plan)
        {
            if(plan==null || plan.AfterRent>=0) return false;
#if READER_QA
            if(fixture!=null) return true;
#endif
            var upgrades=PlayerStore.Instance.networkUpgrade;
            return upgrades!=null && upgrades.TryGetValue(NetworkUpgrade.LANDLORD_GRACE,out var grace)
                && grace!=null && grace.IsUnlocked();
        }

        static void ShowPlan(NightBudget night,RentPlan plan)
        {
            if(night==null) return;
            if(plan!=null)
            {
                Text(RentSummary(plan),890,true);
                if(plan.AfterRent<0) ui.Last.text.name="CSA.Warning";
                Coverage(plan);
                if(GraceOption(plan)) Text(T("planGrace"),890);
            }
            if(!night.Rate.HasValue)
            {
                if(night.NoServicePayment) Compact(T("planNoPayment"),890);
                return;
            }
            ServiceLine(night,plan,true);
            string extra=FutureNights(night,plan);
            if(extra!="") Text(extra,890);
            Compact(BudgetSource(night),890);
        }
    }
}
