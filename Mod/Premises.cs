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
                Compact(right || n>=2?T(labels[n]):"  "+T(labels[n]),widths[n]);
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
            if(s.Adjustment!=0) Text(T("rentImport",Signed(s.Adjustment)),893,true);
        }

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
            if(plan!=null && !s.Uncertain && s.Due>0 && plan.Quote>s.Due)
                Compact(T("rentDifference",N(s.Due),N(plan.Quote-s.Due)),890,true);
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
                    Compact(Range(Math.Max(Book.First,last-Period.Week+1),last)+(recent.Gap?" · "+T("coverageGap"):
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
                string id=T("day",e.Day)+"  "+VoucherId(x.Index);
                string name=Summary(e);
                decimal settled=x.Paid+x.Outlay+x.Principal+x.Interest;
                var line=OpenRow(890,36,Show,id+"    "+name+"  "+Status(e)+"\n"+T("seeItems"),(n&1)==1);
                line.Cell(id,188);
                line.Cell(name+"   ›",233);
                line.Cell(x.Expense==0?"—":N(x.Expense),143,true);
                line.Cell(settled==0?"—":N(settled),147,true);
                line.Cell(N(x.Due),155,true,bold:true);
                line.Show();
            }
            Rule(890,1);
            Text(T("shopFoot"),890);
            if(owns) Text(T("shopLoanNote"),890);
        }
    }
}
