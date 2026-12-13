using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    // The reader, spreadsheet and PDF use the same amounts. The PDF moves
    // checks to its notes and keeps the noncash count outside equity.
    internal sealed class StatementLine
    {
        internal readonly string Key;
        internal readonly Func<Report,decimal> Read;
        internal readonly A[] Accounts;
        internal readonly Flow? Movement;
        internal readonly ActivityFilter Filter;
        internal readonly bool Total,Individual;
        internal StatementLine(string key,Func<Report,decimal> read,A[] accounts,Flow? flow,ActivityFilter filter)
        {
            Key=key; Read=read; Accounts=accounts; Movement=flow; Filter=filter;
            Individual=accounts.Length==1 && key=="a"+accounts[0];
            switch(key)
            {
                case "gross": case "expenses": case "ebit": case "net":
                case "assets": case "owners": case "liabilities": case "inv":
                case "cashEnd": case "fOperating": case "fInvesting": case "fFinancing": case "fcff":
                    Total=true; break;
            }
        }

        bool Active(Report p)
        {
            if(p==null) return false;
            if(Read(p)!=0) return true;
            // A settled bill, fully sold batch or matched receipt and refund
            // can have a zero balance while still supplying useful evidence.
            switch(Key)
            {
                case "fInvesting": return p.Moves.Investing.Received!=0 || p.Moves.Investing.Paid!=0;
                case "fFinancing": return p.Moves.Financing.Received!=0 || p.Moves.Financing.Paid!=0;
                case "fUnclassified": return p.Moves.HasUnknown;
                case "inv": case "fixed": case "xCurrentAssets": case "xCurrentDue": case "working":
                case "xUnassigned": case "capex": case "addInterest": case "paidInterest": break;
                default:
                    if(!Individual) return false;
                    break;
            }
            foreach(var account in Accounts)
                if(p.Debit[account]!=0 || p.Credit[account]!=0) return true;
            return false;
        }

        internal bool Show(Report current,Report prior,bool legacy,bool expanded)
        {
            switch(Key)
            {
                // Retain the main steps even in a week without a sale.
                case "aSales": case "aCost": case "gross": case "expenses": case "ebit": case "net":
                case "aCash": case "inv": case "assets": case "liabilities": case "owners":
                case "cashOpen": case "fOperating": case "change": case "cashEnd": case "fcff":
                    return true;
                // The liquid/current subtotals repeat the next total in
                // shops without property, equipment or long-term loans.
                case "xCurrentAssets":
                    if(!expanded && current.End.Current==current.Assets &&
                        (prior==null || prior.End.Current==prior.Assets)) return false;
                    break;
                case "xCurrentDue":
                    if(!expanded && current.Debt==0 && (prior?.Debt??0)==0) return false;
                    break;
                case "aDepreciation": case "aAccum": case "fixed":
                    if(!legacy) return false;
                    break;
                case "xCountBalance": case "xOtherBalance":
                    if(current.CountedBalance==0 && (prior?.CountedBalance??0)==0) return false;
                    return true;
                case "xRemainingBridge":
                    if(current.StockDifference==0 && (prior?.StockDifference??0)==0) return false;
                    break;
            }
            return expanded || Active(current) || Active(prior);
        }
    }

    internal static class StatementLayout
    {
        internal static readonly A[] Stock={A.Raw,A.Wip,A.Goods,A.Energy};
        internal static readonly A[] Current=Stock.Concat(new[]{A.Cash,A.Receivable,A.Prepaid}).ToArray();
        internal static readonly A[] Assets=Current.Concat(new[]{A.Equipment,A.Accum,A.Shop}).ToArray();
        internal static readonly A[] Rights=Book.Income.Concat(new[]{A.Capital,A.Draw,A.Retained}).ToArray();
        internal static readonly A[] Operations={A.Sales,A.Cost,A.Expense,A.Rent,A.Depreciation,A.Loss};
        internal static readonly string[] Titles={"profit","position","flow","equity"};
        internal static readonly StatementLine[][] Sheets=Build();

        static StatementLine[][] Build()
        {
            var all=(A[])Enum.GetValues(typeof(A));
            var cash=new[]{A.Cash};
            var rows=new List<StatementLine>();
            void Value(string key,Func<Report,decimal> get,A[] accounts,Flow? flow=null,ActivityFilter filter=ActivityFilter.All)
                =>rows.Add(new StatementLine(key,get,accounts,flow,filter));
            StatementLine[] Sheet()
            {
                var result=rows.ToArray();
                rows.Clear();
                return result;
            }

            Value("aSales",p=>p.Revenue,new[]{A.Sales});
            Value("aCost",p=>p.Cost,new[]{A.Cost});
            Value("gross",p=>p.Gross,new[]{A.Sales,A.Cost});
            foreach(var a in new[]{A.Expense,A.Rent,A.Depreciation,A.Loss})
                Value("a"+a,p=>p.Activity[a],new[]{a});
            Value("expenses",p=>p.Expenses,new[]{A.Expense,A.Rent,A.Depreciation,A.Loss});
            Value("ebit",p=>p.EBIT,Operations);
            Value("aInterest",p=>p.Interest,new[]{A.Interest});
            Value("aOther",p=>-p.Activity[A.Other],new[]{A.Other});
            Value("net",p=>p.Profit,Book.Income);
            var profit=Sheet();

            foreach(var a in new[]{A.Cash,A.Receivable,A.Prepaid,A.Raw,A.Wip,A.Goods,A.Energy})
                Value("a"+a,p=>p.End[a],new[]{a});
            Value("inv",p=>p.Inventory,Stock);
            Value("xCurrentAssets",p=>p.End.Current,Current);
            foreach(var a in new[]{A.Equipment,A.Shop,A.Accum}) Value("a"+a,p=>p.End[a],new[]{a});
            Value("fixed",p=>p.End[A.Equipment]+p.End[A.Accum],new[]{A.Equipment,A.Accum});
            Value("assets",p=>p.Assets,Assets);
            Value("aPayable",p=>-p.End[A.Payable],new[]{A.Payable});
            Value("aRentDue",p=>-p.End[A.RentDue],new[]{A.RentDue});
            Value("xCurrentDue",p=>p.End.Due,new[]{A.Payable,A.RentDue});
            Value("aDebt",p=>p.Debt,new[]{A.Debt});
            Value("liabilities",p=>p.Liabilities,new[]{A.Payable,A.RentDue,A.Debt});
            foreach(var a in new[]{A.Capital,A.Draw,A.Retained}) Value("a"+a,p=>-p.End[a],new[]{a});
            Value("unclosed",p=>p.End.Earnings,Book.Income);
            Value("owners",p=>p.Equity,Rights);
            Value("xUnassigned",p=>-p.End[A.Suspense],new[]{A.Suspense});
            Value("positionCheck",p=>p.PositionCheck,all);
            Value("xCountBalance",p=>p.CountedBalance,new[]{A.Suspense});
            Value("xOtherBalance",p=>p.OtherDifference,new[]{A.Suspense});
            var position=Sheet();

            Value("cashOpen",p=>p.Opening[A.Cash],cash);
            Value("opIn",p=>p.Moves.Operating.Received,cash,Flow.Operating,ActivityFilter.Received);
            Value("opOut",p=>-p.Moves.Operating.Paid,cash,Flow.Operating,ActivityFilter.Paid);
            Value("fOperating",p=>p.Operating,cash,Flow.Operating);
            Value("invIn",p=>p.Moves.Investing.Received,cash,Flow.Investing,ActivityFilter.Received);
            Value("invOut",p=>-p.Moves.Investing.Paid,cash,Flow.Investing,ActivityFilter.Paid);
            Value("fInvesting",p=>p.Investing,cash,Flow.Investing);
            Value("finIn",p=>p.Moves.Financing.Received,cash,Flow.Financing,ActivityFilter.Received);
            Value("finOut",p=>-p.Moves.Financing.Paid,cash,Flow.Financing,ActivityFilter.Paid);
            Value("fFinancing",p=>p.Financing,cash,Flow.Financing);
            Value("fUnclassified",p=>p.Unknown,cash,Flow.Unclassified);
            Value("restartCash",p=>p.GapCash,cash);
            Value("change",p=>p.Cash-p.Opening[A.Cash],cash);
            Value("cashEnd",p=>p.Cash,cash);
            Value("discrepancy",p=>p.CashCheck,cash);
            var flow=Sheet();

            Value("restartEquity",p=>p.GapEquity,Rights);
            Value("equityCheck",p=>p.EquityCheck,Rights);
            Value("ebit",p=>p.EBIT,Operations);
            Value("operatingOther",p=>p.OperatingOther,new[]{A.Other});
            Value("noncash",p=>p.NonCash,new[]{A.Depreciation,A.Loss,A.Cost,A.Expense,A.Equipment});
            Value("working",p=>-p.WorkingChange,Stock.Concat(new[]{A.Receivable,A.Prepaid,A.Payable,A.RentDue}).ToArray());
            Value("xStockDifference",p=>p.StockDifference,new[]{A.Suspense});
            Value("paidInterest",p=>-p.Interest,new[]{A.Interest});
            Value("fOperating",p=>p.Operating,cash,Flow.Operating);
            Value("addInterest",p=>p.Interest,new[]{A.Interest});
            Value("capex",p=>-p.Capex,new[]{A.Equipment,A.Shop});
            Value("fcff",p=>p.Free,all);
            Value("bridge",p=>p.BridgeCheck,all);
            Value("xRemainingBridge",p=>p.RemainingBridge,all);
            return new[]{profit,position,flow,Sheet()};
        }
    }
}
