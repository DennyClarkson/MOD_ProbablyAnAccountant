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
            Check(s.Gap && s.Property==600 && s.Principal==125 && s.Interest==5 &&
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
        public static void Run()
        {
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
