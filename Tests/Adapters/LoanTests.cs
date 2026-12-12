using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static void LoanReplay()
        {
            void Receive(int amount)
            {
                Store.playerCash += amount;
                Store.runStats.georgioPaidBack += amount;
                Call(typeof(Economy), "Collection", "Postfix", amount);
            }

            var b = Start();
            Store.playerCash -= 40;
            Store.runStats.georgioLent = 40;
            Call(typeof(Economy), "Advance", "Postfix", 40);
            b = Reload(b);
            Call(typeof(Economy), "Advance", "Postfix", 40);
            b.Post("vending.sale#3", A.Receivable, A.Sales, 17);
            Receive(15);
            b = Reload(b);
            Call(typeof(Economy), "Collection", "Postfix", 15);
            Check(b.Cash == 75 && b.Balance(A.Receivable) == 42 && b.GeorgioPrincipal(1) == 25 &&
                b.Balance(A.Other) == 0 && b.Journal.Count == 4, "part repayment and duplicate loan callbacks after reload");
            Receive(15);
            Receive(18);
            b = Reload(b);
            Call(typeof(Economy), "Collection", "Postfix", 18);
            Check(b.Cash == 108 && b.Balance(A.Receivable) == 17 && b.GeorgioPrincipal(1) == 0 &&
                b.Balance(A.Other) == -8 && NetCash(b, Flow.Investing) == 8,
                "same-sized instalments and mixed final payment leave the vending balance intact");
            Receive(3);
            Call(typeof(Economy), "Collection", "Postfix", 3);
            Call(typeof(Economy), "Collection", "Postfix", 0);
            Call(typeof(Economy), "Advance", "Postfix", -1);
            b.Close(1, Store.playerCash);
            var r = new Report(b, 1, 1);
            Check(r.Verified && r.Cash == 111 && r.Investing == 11 && r.BridgeCheck == 0 &&
                r.End[A.Receivable] == 17 && r.Profit == 28 && r.OperatingOther == 0,
                "subsequent investment return never pays down a machine's till");

            b = Start();
            Store.runStats.georgioLent = 55;
            Store.runStats.georgioPaidBack = 22;
            Install(false).till = 19;
            Economy.Import(b);
            b = Reload(b);
            Check(b.Balance(A.Receivable) == 52 && b.GeorgioPrincipal(1) == 33 &&
                b.Journal.Count(e => e.Id == "Georgio.opening/1" && e.Kind == Kind.Opening) == 1,
                "mid-loan installation separates loan principal from an existing vending till");
            Receive(37);
            Check(b.Balance(A.Receivable) == 19 && b.GeorgioPrincipal(1) == 0 && b.Balance(A.Other) == -4,
                "mid-loan repayment uses prior cumulative receipts");

            b = Start();
            Install(false).till = 31;
            Economy.Import(b);
            b.Close(1, Store.playerCash);
            b.Post("vending.sale#2", A.Receivable, A.Sales, 19);
            Store.runStats.georgioLent = 40;
            Receive(10);
            Check(b.Balance(A.Receivable) == 50 && b.Balance(A.Suspense) == -10 && b.Cash == 110 &&
                b.Journal.Last().Missing, "missing loan source does not release an imported or observed vending balance");

            b=Start();
            Install(false).till=17;
            Store.loanOfferedToGeorgio=40;
            Store.dayWhenLoanOfferedGeorgio=1;
            Economy.Import(b);
            b=Reload(b);
            Check(b.GeorgioPrincipal(1)==40 && b.Balance(A.Receivable)==57,
                "old save with empty counters has a confirmed outstanding loan");
            Receive(160);
            Store.loanOfferedToGeorgio=0;
            Call(typeof(Economy),"Collection","Postfix",160);
            Check(b.GeorgioPrincipal(1)==0 && b.Balance(A.Receivable)==17 && b.Balance(A.Other)==-120 &&
                b.Cash==260 && NetCash(b,Flow.Investing)==160,"old loan principal recovered without touching till");
            b=Start();
            Store.loanOfferedToGeorgio=40;
            Store.dayWhenLoanOfferedGeorgio=2;
            Economy.Import(b);
            Check(b.GeorgioPrincipal(1)==0, "future offer cannot create a loan");
        }
    }
}
