using System;
using System.Linq;

namespace ProbablyAccountant
{
    static class LeaseAndBaseTests
    {
        static void Check(bool ok,string message)
        {
            if(!ok) throw new Exception("Lease/BASE "+message);
        }
        static void ShopChecks()
        {
            var b=new Book("week-2",8);
            b.Opening(A.Cash,516);
            for(int i=0;i<6;i++){ b.LeaseClose(true,209,0); b.Close(b.Day,b.Cash); }
            var prior=Storage.Encode(b,null,null);
            var s=new ShopTrace(b,8,14);
            Check(s.Expense==179.14m && s.Due==179.14m && s.Rows.Count==6 && !s.PaidToday &&
                s.Paid==0 && !s.Gap,"live quoted rent is not an extra accrual");
            b.RentPayment(209); b.RentPayment(209);
            int stop=b.Journal.Count;
            s=new ShopTrace(b,14,14,stop);
            Check(s.Opening==179.14m && s.Expense==29.86m && s.Paid==209 && s.Due==0 &&
                s.PaidToday && s.Rows.Count==1 && b.Cash==307,"14th day payment and observed cash");
            b.Post("mortgage.down/14",A.Shop,A.Cash,100,Flow.Investing);
            b.Post("mortgage.loan/14",A.Shop,A.Debt,500);
            b.LeaseClose(false,0,0); b.Close(14,b.Cash);
            Check(new ShopTrace(b,14,14,stop).Property==0,"no later purchase on rent slip");
            s=new ShopTrace(b,8,14);
            Check(s.Expense==209 && s.Paid==209 && s.Due==0 && !s.PaidToday &&
                s.Property==600 && s.Debt==500 && s.Funding==500 && s.TotalCash==309,
                "full week payment and acquisition");
            b.Post("mortgage.principal/3",A.Debt,A.Cash,125,Flow.Financing);
            b.Post("mortgage.interest/3",A.Interest,A.Cash,5,Flow.Operating);
            for(int i=15;i<=28;i++) b.Close(i,b.Cash);
            s=new ShopTrace(b,1,28);
            Check(!s.Gap && s.Property==600 && s.Principal==125 && s.Interest==5 &&
                s.TotalCash==439 && s.Debt==375 && s.Expense==209 && s.Paid==209 &&
                s.Rows.Count==11,"monthly sweep is not a refund");
            s=new ShopTrace(b,29,29);
            Check(s.Property==600 && s.Debt==375 && !s.Rows.Any() && s.TotalCash==0,"opening mortgage position");
            b=Storage.Decode(prior,"week-2",null);
            b.RentGrace(209);
            s=new ShopTrace(b,8,14);
            Check(s.GraceToday && !s.PaidToday && s.Due==209 && s.Paid==0 && s.Property==0 &&
                s.Rows.Count==7,"deferral branch replaces the paid future");
            b.Close(14,b.Cash);
            for(int i=15;i<=20;i++){ b.LeaseClose(true,220,209); b.Close(i,b.Cash); }
            b.RentPayment(429); b.Close(21,b.Cash);
            s=new ShopTrace(b,15,21);
            Check(s.Opening==209 && s.Expense==220 && s.Paid==429 && s.Due==0 &&
                s.Rows.Last().Due==0 && s.Adjustment==0,"late rent does not double expenses");
            b=new Book("rent-import",4);
            b.Opening(A.Cash,400); b.LeaseOpening(70,100); b.LeaseClose(true,70,100);
            b.Close(4,b.Cash);
            s=new ShopTrace(b,4,4);
            Check(s.Adjustment==130 && s.Expense==10 && s.Due==140 && s.TotalCash==0,"opening due kept separate");
            b.LeaseClose(true,70,100); // abandoned unclosed day
            b.ResumeAfterGap(8);
            b.Opening(A.Cash,300); b.LeaseOpening(77,100); b.LeaseClose(true,77,100);
            b.Close(8,b.Cash);
            s=new ShopTrace(b,4,8);
            Check(s.Adjustment==90 && s.Expense==21 && s.Paid==0 && s.Due==111 && s.Gap &&
                s.Rows.All(x=>b.Journal[x.Index].Day!=5),"restart excludes provisional tail and its reversal");
            b.Post("property/9",A.Shop,A.Cash,200,Flow.Investing);
            b.LeaseClose(false,0,0); b.Close(9,b.Cash);
            s=new ShopTrace(b,9,9);
            Check(s.Opening==111 && s.Due==0 && s.Expense==-111 && s.Outlay==200 && s.Paid==0 &&
                s.Property==200,"cash buyout reverses uncharged rent without a payment");
            b.Issue(b.Id("mortgage.schedule"));
            Check(new ShopTrace(b,10,10).Uncertain && !new ShopTrace(b,9,9).Uncertain,
                "review flag confined to its period");
        }
        static void RentPlans()
        {
            var b=new Book("forecast",19);
            b.Opening(A.Cash,244);
            RentPlan Read(int days=1,decimal quote=219)=>NightBudget.Read(b,b.Day,b.Cash)?.Rent(days,quote);
            Check(Read().Night.LastBill==null && !Read().Night.NoServicePayment && Read().AtPayment==null && Read().AfterRent==25,
                "no invoice history is different from free nights");
            b.Power("converter#1",null,3);
            b.Post("daytime",A.Expense,A.Cash,24,Flow.Operating);
            b.Power("service/19/POWER_SERVICE",null,6);
            b.Post("service/19/INSURANCE_SERVICE",A.Expense,A.Cash,5,Flow.Operating);
            b.Post("service/19/JANITORIAL_SERVICE",A.Expense,A.Cash,4,Flow.Operating);
            Check(Read()==null,"no projection mid-settlement");
            b.LeaseClose(true,219,0);
            b.Close(19,202);
            string before=Storage.Encode(b,null,null);
            var plan=Read();
            Check(plan.Day==20 && plan.DueDay==21 && plan.Night.LastBill==15 && plan.AfterRent==-17 &&
                plan.AtPayment==-32 && plan.AfterNight==-47 && before==Storage.Encode(b,null,null),
                "cash to rent differs from cash through the night without changing the book");
            Check(plan.Tonight==187 && Read(0).Tonight==-32 && plan.Covered==202m/219m &&
                Read(6,100).Covered==1,"rent today and a future rent use different cash estimates");
            Check(Read(0).AtPayment==-17 && Read(0).AfterNight==-32 &&
                Read(6,100).AtPayment==12 && Read(6,100).AfterNight==-3,
                "no extra night charged before the visit, including the start of the week");
            Check(Read(-1)==null && Read(7)==null && Read(0,0)==null &&
                NightBudget.Read(b,19,b.Cash)==null && NightBudget.Read(b,20,203)==null,
                "reject invalid quotes, stale dates and unconfirmed cash");
            var fresh=NightBudget.Read(b,20,202,17);
            Check(fresh.LastBill==15 && fresh.Rate==17 && fresh.AfterServices==185 &&
                fresh.Rent(1,219).AtPayment==-34 && fresh.Rent(1,219).AfterNight==-51 &&
                fresh.Rent(0,219).AtPayment==-17 && fresh.Rent(0,219).AfterNight==-34,
                "new quote replaces but never adds to the last paid basket");
            Check(NightBudget.Read(b,20,202,0).Rent(2,219).AfterNight==-17 &&
                NightBudget.Read(b,20,202,-1)==null && NightBudget.Read(b,20,202,(decimal)int.MaxValue+1)==null,
                "an explicitly free quote differs from missing or malformed prices");
            Check(Storage.Encode(b,null,null)==before,"forecast does not store a quote");
            b.Post("sale",A.Cash,A.Sales,32,Flow.Operating);
            Check(Read().AtPayment==0 && Read().AfterNight==-15,"break-even payment including current receipts");
            b.RentGrace(219);
            Check(Read()==null && b.Journal[NightBudget.Read(b,b.Day,b.Cash).Settlement].Kind==Kind.Grace,
                "deferred rent has a direct link and no second warning");
            b=Storage.Decode(before,"forecast",null);
            Check(Read().AtPayment==-32,"restore recomputes the estimate");
            b.RentPayment(219);
            Check(Read()==null,"no second warning after payment");
            b=Storage.Decode(before,"forecast",null);
            b.Post("sale",A.Cash,A.Sales,45,Flow.Operating);
            Check(Read().AtPayment==13 && Read().AfterNight==-2,"rent covered, following services short");
            var closed=NightBudget.Read(b,20,247,17).Rent(1,219);
            Check(closed.AtPayment==11 && closed.AfterNight==-6,"quote after shutter closure");
            b.Power("service/20/POWER_SERVICE",null,7);
            b.Post("service/20/INSURANCE_SERVICE",A.Expense,A.Cash,5,Flow.Operating);
            b.Post("service/20/JANITORIAL_SERVICE",A.Expense,A.Cash,5,Flow.Operating);
            Check(NightBudget.Read(b,20,230,17)==null,"no estimate while charging services");
            b.Close(20,230);
            Check(Read(0).AtPayment==11 && Read(0).AfterNight==-6,"payment date after a price increase");
            b.RentPayment(219);
            var paid=NightBudget.Read(b,21,11);
            Check(paid.Settled && b.Journal[paid.Settlement].Kind==Kind.RentPayment && paid.Rent(0,219)==null && paid.AfterServices==-6,
                "after paying rent only services remain");
            Check(NightBudget.Read(b,21,11,11).AfterServices==0,"new evening price after rent");
            b.Close(21,b.Cash);
            Check(NightBudget.Read(b,22,11).AfterServices==null && NightBudget.Read(b,22,11,8).AfterServices==3,
                "quote works without a previous paid night");

            void WithNight(Action events)
            {
                b=new Book("sample",1);
                b.Opening(A.Cash,100);
                b.Power("service/1/POWER_SERVICE",null,5);
                events();
                b.Close(1,b.Cash);
            }
            WithNight(()=>{});
            b.Close(2,b.Cash);
            Check(Read().Night.LastBill==null && Read().Night.NoServicePayment && Read().AtPayment==null,
                "no service debit last night does not imply a zero quote or repeat an older invoice");
            b=Storage.Decode(Storage.Encode(b,null,null),"sample",null);
            var free=NightBudget.Read(b,b.Day,b.Cash,0);
            Check(free.NoServicePayment && free.LastBill==null && free.AfterServices==b.Cash &&
                free.Rent(4,229).AfterNight==b.Cash-229 && Read().Night.Rate==null,
                "only live selection establishes zero after restore");
            var poor=new Book("shortfall",25);
            poor.Opening(A.Cash,11);
            var sample=NightBudget.Read(poor,25,11,17).Rent(3,229);
            Check(sample.AfterRent==-218 && sample.Tonight==-6 && sample.AtPayment==-269 &&
                sample.AfterNight==-286 && sample.Covered==11m/229m,"independent D25 tonight, current rent and projected scenarios");
            poor.Post("cash",A.Expense,A.Cash,12,Flow.Operating);
            Check(NightBudget.Read(poor,25,-1).Rent(3,229).Covered==0,"negative cash cannot extend the gauge");
            WithNight(()=>b.Reconcile(83));
            Check(Read().Night.LastBill==null && !Read().Night.NoServicePayment,"unclassified cash during the last night");
            WithNight(()=>b.Post("service/1/UNKNOWN",A.Expense,A.Cash,3));
            Check(Read().Night.LastBill==null,"incomplete invoice set");
            WithNight(()=>{
                b.Post("service/1/FEE",A.Expense,A.Cash,4,Flow.Operating);
                b.ReversePost("service/1/FEE");
            });
            Check(Read().Night.LastBill==null,"do not assume a reversed bill repeats");
            WithNight(()=>{
                b.Gift("material",new Part("gift","grain"));
                b.Start("work","job",new Part("gift","grain"));
                b.Power("service/1/CURRENT_CONVERTER_SERVICE",null,4);
                Check(b.AssignConverter("job",b.Journal.Last(),0,4,false),"invoice allocated");
            });
            Check(Read().Night.LastBill==9,"production power counted once at the cash invoice");
            b.ResumeAfterGap(5);
            b.Opening(A.Cash,200);
            Check(Read()==null,"no forecast across an unfinished restart");
            b.Power("service/5/POWER_SERVICE",null,5);
            b.Close(5,b.Cash);
            Check(Read().Night.LastBill==null && !Read().Night.NoServicePayment,"no extrapolation from a restart");
        }

        public static void Run()
        {
            RentPlans();
            var b=new Book("tenant",1);
            b.Opening(A.Cash,1000);
            void Close(decimal weekly, decimal carried, bool renting=true)
            {
                b.LeaseClose(renting,weekly,carried);
                b.Close(b.Day,b.Cash);
            }
            for(int i=0;i<6;i++) Close(101,0);
            Check(b.Balance(A.RentDue)==-86.57m && b.Cash==1000,"rounded daily accrual");
            b.RentGrace(101); b.RentGrace(101);
            Close(113,101);
            var r=new Report(b,1,7);
            Check(r.Verified && r.Profit==-101 && r.Liabilities==101 && r.BridgeCheck==0
                && r.Operating==0 && r.End.Due==101,"grace with increase");
            string past=Storage.Encode(b,(_,__)=>throw new Exception("unexpected block"),_=>null);
            for(int i=0;i<6;i++) Close(113,101);
            b.RentPayment(214); b.RentPayment(214); Close(126,0);
            r=new Report(b,8,14);
            Check(r.Verified && r.Profit==-113 && r.End.Due==0 && r.Operating==-214 && r.BridgeCheck==0,"arrears settled once");
            b=Storage.Decode(past,"tenant",_=>null);
            Check(b.Day==8 && b.Cash==1000 && b.Balance(A.RentDue)==-101 && !b.Journal.Any(e=>e.Kind==Kind.RentPayment),"rollback");
            for(int i=0;i<6;i++) Close(113,101);
            b.RentPayment(214);
            b.Post("down",A.Shop,A.Cash,100,Flow.Investing); b.Post("loan",A.Shop,A.Debt,400);
            Close(0,0,false);
            Close(0,0,false);
            r=new Report(b,8,15);
            Check(r.Verified && r.End[A.Shop]==500 && r.Profit==-113 && r.Capex==100
                && r.Debt==400 && r.Cash==686 && r.BridgeCheck==0,"mortgage replacement");
            b=new Book("import",4);
            b.Opening(A.Cash,300); b.LeaseOpening(70,100);
            Check(b.Balance(A.RentDue)==-130,"opening accrual");
            for(int i=0;i<3;i++) Close(70,100);
            b.RentPayment(170); Close(77,0);
            r=new Report(b,4,7);
            Check(r.Verified && r.Profit==-40 && r.Operating==-170 && r.Cash==130,"mid-week install");
            b=new Book("base",1); b.Opening(A.Cash,200);
            var raw=new Part("mod/raw","raw",1,5,A.Raw);
            Part left=new Part("mod/left","left",2,3), right=new Part("mod/right","right",1,2);
            b.Buy("in",101,raw); b.Start("craft","work",raw); b.Finish("out","work",left,right);
            Check(b.Lots[left.Key].Cost==75.75m && b.Lots[right.Key].Cost==25.25m &&
                b.Lots[left.Key].Estimated && b.Balance(A.Wip)==0,"real cost and BASE weights");
            b.Finish("custom","unseen",new Part("custom","mod",3,7));
            b.Finish("custom","unseen",new Part("custom","mod",3,7));
            Check(b.Lots["custom"].Qty==3 && b.Lots["custom"].Cost==21 && b.Lots["custom"].Estimated &&
                b.Journal.Last().Kind==Kind.Base && b.Cash==99 && b.Balance(A.Suspense)==-21,"estimated receipt");
            b.BaseReceipt("unknown",new Part("unknown","mod"),null);
            b.Close(1,99);
            r=new Report(b,1,1);
            Check(b.Lots["unknown"].Missing && r.Profit==0 && r.Revenue==0 && !r.Verified,"no manufactured income");
            b=new Book("custom-recipe",1);
            b.Opening(A.Cash,60);
            b.Start("consume","unpriced",raw);
            string wip=Storage.Encode(b,(_,__)=>throw new Exception("unexpected block"),_=>null);
            b=Storage.Decode(wip,"custom-recipe",_=>null);
            var product=new Part("finished","new",3,7);
            var progress=new Part("residue","residue",.5m,1,A.Wip);
            b.Finish("finish","unpriced",product,progress);
            b.Finish("finish","unpriced",product);
            Check(b.Lots[progress.Key].Missing && b.Lots[progress.Key].Qty==.5m &&
                b.Lots[progress.Key].Net==0, "unknown residual progress has no standalone BASE");
            Check(!b.Lots.ContainsKey("unpriced") && b.Lots[product.Key].Cost==21 &&
                b.Lots[product.Key].Qty==3 && b.Lots[product.Key].Estimated &&
                b.Journal.Last().Kind==Kind.Base && b.Balance(A.Suspense)==-21 &&
                b.Balance(A.Wip)==0 && b.Cash==60,"missing input converted to BASE once");
            b.Gift("free",raw);
            b.Start("use-free","known",raw);
            b.Finish("free-finish","known",left);
            Check(b.Lots[left.Key].Cost==0 && !b.Lots[left.Key].Estimated &&
                b.Journal.Last().Kind==Kind.Finish,"confirmed free stock stays free");
            b.Buy("paid",12,raw);
            b.Start("mix","partial",raw,new Part("absent","unseen"));
            b.Finish("mix-finish","partial",right);
            Check(b.Lots[right.Key].Cost==12 && b.Lots[right.Key].Missing &&
                b.Balance(A.Wip)==0 && b.Balance(A.Suspense)==-21,"retain partial cost pending review");
            b.Close(1,48);
            r=new Report(b,1,1);
            Check(r.Profit==0 && r.Revenue==0 && r.Cash==48 && r.Inventory==33 && !r.Verified,
                "BASE and incomplete material costs never create sales");
            ShopChecks();
            Console.WriteLine("Lease and BASE: 15 checks + 12 property tracing checks.");
        }
    }
}
