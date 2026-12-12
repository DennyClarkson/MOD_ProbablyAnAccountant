namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static void CloseShopDay(Book b)
        {
            b.LeaseClose(Store.IsPayingRent(), Store.rentValue, Store.temporaryRent);
            b.Close(b.Day, Store.playerCash);
        }

        static void ShopLease()
        {
            var b = Start();
            Client.identifier = "landlordVending";
            UnlockDevice(false);
            Store.rentValue = 35;
            CloseShopDay(b);
            Check(b.Balance(A.Rent) == 5 && b.Balance(A.RentDue) == -5 && b.Cash == 100,
                "installed device follows the new weekly quote without an upfront fee");
            while (b.Day < 7) CloseShopDay(b);
            Store.temporaryRent = 35;
            Call(typeof(Economy), "Grace", "Postfix");
            Store.rentValue = 42;
            CloseShopDay(b);
            Check(b.Cash == 100 && b.Balance(A.RentDue) == -35 && b.Balance(A.Rent) == 35,
                "grace carries the old quote and skips a second accrual");
            while (b.Day < 14) CloseShopDay(b);
            Store.playerCash -= 77;
            Call(typeof(Economy), "Rent", "Postfix", 77);
            Store.temporaryRent = 0;
            Store.rentValue = 49;
            CloseShopDay(b);
            Check(b.Cash == 23 && b.Balance(A.RentDue) == 0 && b.Balance(A.Rent) == 77 &&
                NetCash(b, Flow.Operating) == -77 && b.Balance(A.Suspense) == 0,
                "settlement includes arrears once and ignores next week's quote");

            b = Start();
            Store.rentValue = 21;
            while (b.Day < 7) CloseShopDay(b);
            Store.playerCash -= 86;
            Call(typeof(Economy), "Property", "Postfix", 86);
            Store.IsPropertyPaid = true;
            CloseShopDay(b);
            Check(b.Cash == 14 && NetCash(b, Flow.Investing) == -86 && b.Balance(A.Shop) == 86 &&
                b.Balance(A.RentDue) == 0 && b.Balance(A.Rent) == 0 && b.Balance(A.Suspense) == 0,
                "buyout clears unpaid accrual at close without an extra rent payment");

            b = Start();
            Store.isPayingMortgage = true;
            Store.mortgageTotalWeeks = Store.mortgageWeekLeft = 3;
            Store.propertyBoughtAt = 50;
            Store.mortgageDownPaid = 13;
            Store.playerCash -= 13;
            Call(typeof(Economy), "Mortgage", "Postfix", 63, 13);
            Check(b.Cash == 87 && NetCash(b, Flow.Investing) == -13 && b.Balance(A.Shop) == 63 &&
                b.Balance(A.Debt) == -50 && NetCash(b, Flow.Financing) == 0, "mortgage counts the down payment once");
            Store.mortgageWeekLeft = 2;
            Store.playerCash -= 19;
            Call(typeof(Economy), "Repayment", "Postfix", 19);
            b = Reload(b);
            Check(b.Balance(A.Debt) == -33.33m && b.Balance(A.Interest) == 2.33m && b.Cash == 68,
                "weekly principal follows remaining weeks across reload");

            var goods = Stock.Add("repo");
            Buy(goods, 6);
            object[] args = { null };
            Call(typeof(Economy), "Repo", "Prefix", args);
            goods.Destroy();
            Call(typeof(Economy), "Repo", "Postfix", args);
            Check(b.Balance(A.Loss) == 6 && b.Cash == 62 && b.Balance(A.Debt) == -33.33m,
                "repossession releases inventory cost without paying down principal");
            foreach (int left in new[] { 1, 0 })
            {
                Store.mortgageWeekLeft = left;
                Store.playerCash -= 19;
                Call(typeof(Economy), "Repayment", "Postfix", 19);
            }
            Check(b.Balance(A.Debt) == 0 && b.Balance(A.Interest) == 7 && b.Cash == 24 &&
                NetCash(b, Flow.Financing) == -50 && NetCash(b, Flow.Operating) == -13,
                "same-day payoff retires rounded principal once and separates interest");

            b = Start();
            Store.isPayingMortgage = true;
            Store.mortgageTotalWeeks = 3;
            Store.mortgageWeekLeft = 2;
            Store.propertyBoughtAt = 50;
            Store.mortgageDownPaid = 13;
            Economy.Import(b);
            Check(b.Balance(A.Shop) == 63 && b.Balance(A.Debt) == -33.33m && b.Cash == 100,
                "mid-mortgage opening uses gross shop price and outstanding principal");
            OldMortgage();
            SameDayPurchase();
        }

        static void OldMortgage()
        {
            var b = Start();
            Store.isPayingMortgage = true;
            Store.mortgageWeekLeft = 2;
            Store.propertyBoughtAt = 14000;
            b.Opening(A.Cash,3000);
            Store.playerCash += 3000;
            Economy.Import(b);
            Check(b.Balance(A.Shop)==17000 && b.Balance(A.Debt)==-2000,
                "legacy loan panel down payment and term");
            b=Reload(b);
            foreach (int left in new[]{1,0})
            {
                Store.mortgageWeekLeft=left;
                Store.playerCash-=1269;
                Call(typeof(Economy),"Repayment","Postfix",1269);
                int count=b.Journal.Count;
                b=Reload(b);
                Call(typeof(Economy),"Repayment","Postfix",1269);
                Check(b.Journal.Count==count,"repayment repeated after restore "+left);
            }
            Check(b.Balance(A.Debt)==0 && NetCash(b,Flow.Financing)==-2000 &&
                b.Balance(A.Interest)==538 && b.Cash==562,"old mortgage early payoff");
            b=Start();
            Store.IsPropertyPaid=true;
            Store.runStats.storePrice=15200;
            Economy.Import(b);
            Check(b.Balance(A.Shop)==15200 && b.Balance(A.Debt)==0,"cash buyout has no implicit down payment");

            b=Start();
            Store.isPayingMortgage=true;
            Store.mortgageWeekLeft=2;
            Store.propertyBoughtAt=14000;
            b.Opening(A.Shop,14000);
            b.Issue(b.Id("mortgage.terms"));
            b.Close(1,100);
            var pending=Reload(b);
            Economy.Resume(b);
            Economy.Resume(b);
            var today=b.Journal[b.Journal.Count-1];
            Check(b.Balance(A.Shop)==17000 && b.Balance(A.Debt)==-2000 &&
                today.Id=="mortgage.review/2" && today.Lines.Count==2 && b.Cash==100 &&
                b.LastClose(1).End[A.Shop]==14000 && b.LastClose(1).End[A.Debt]==0,
                "recognised legacy opening corrected prospectively without restating history");
            Main.Current=pending;
            pending.Issue(pending.Id("mortgage.schedule"));
            Economy.Resume(pending);
            Check(pending.Balance(A.Shop)==14000 && pending.Balance(A.Debt)==0,
                "unallocated old payment prevents a guessed opening correction");
        }

        static void SameDayPurchase()
        {
            foreach(bool grace in new[]{true,false})
            {
                var b=Start();
                Store.rentValue=35;
                while(b.Day<7) CloseShopDay(b);
                if(grace)
                {
                    Store.temporaryRent=35;
                    Call(typeof(Economy),"Grace","Postfix");
                }
                else
                {
                    Store.playerCash-=35;
                    Call(typeof(Economy),"Rent","Postfix",35);
                }
                Store.propertyBoughtAt=50;
                Store.isPayingMortgage=true;
                Store.mortgageDownPaid=13;
                Store.mortgageWeekLeft=Store.mortgageTotalWeeks=3;
                Store.playerCash-=13;
                Call(typeof(Economy),"Mortgage","Postfix",63,13);
                CloseShopDay(b);
                Check(b.Balance(A.RentDue)==0 && b.Balance(A.Rent)==(grace?0:35) &&
                    b.Cash==(grace?87:52) && b.Balance(A.Suspense)==0,
                    "same-day mortgage preserves only paid rent, grace="+grace);
                CloseShopDay(b);
                Check(new Report(b,8,8).Activity[A.Rent]==0,"no deferred rent reversal in week two, grace="+grace);
            }
        }
    }
}
