using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    internal enum A : byte
    {
        Cash, Raw, Wip, Goods, Energy, Receivable, Prepaid, Equipment, Accum,
        Payable, Debt, Capital, Draw, Retained, Sales, Cost, Expense, Depreciation,
        Interest, Loss, Other, Suspense, Rent, RentDue, Shop
    }
    internal enum Flow : byte { None, Operating, Investing, Financing, Unclassified }
    internal enum Kind : byte
    {
        Opening, Buy, Sell, Use, Start, Finish, Power, Move, Gift, Post, Issue, Adjust,
        Depreciation, Impairment, Transfer, Seal, Policy, Gap, Reversal, Rent, Grace, RentPayment, Base
    }
    internal sealed class Part
    {
        public string Key, Type;
        public decimal Qty, Weight;
        public A Account;
        public Part(string key, string type, decimal qty=1, decimal weight=1, A account=A.Goods)
        {
            Key=key; Type=type; Qty=qty; Weight=weight; Account=account;
        }
    }
    internal sealed class Lot
    {
        public string Type;
        public A Account;
        public decimal Qty, Cost, Reserve;
        public bool Missing, Estimated;
        public int Life, Used;
        public decimal Net => Cost-Reserve;
        public Lot Copy() => (Lot)MemberwiseClone();
    }
    internal sealed class Line
    {
        public A Debit, Credit;
        public decimal Amount;
        public Flow Flow;
        public string Item="";
        public decimal Delta(A a) => (Debit==a ? Amount : 0)-(Credit==a ? Amount : 0);
    }
    internal sealed class Entry
    {
        public int Day;
        public string Id="", Item="";
        public Kind Kind;
        public bool Estimated, Missing;
        public List<Line> Lines=new List<Line>();
        // Only day seals carry these. A historical model and policy belong to their own day.
        public bool Impairment;
        public decimal Rate;
        public decimal? Valuation;
        public int Model=1;
    }
    internal static class Period
    {
        public const int Week=7, Month=4*Week;
        public static int Start(int day,int length) => day-(day-1)%length;
        public static int Number(int day,int length) => 1+(day-1)/length;
    }
    internal sealed partial class Book
    {
        public string Run;
        public int First, Day;
        public Dictionary<string,Lot> Lots=new Dictionary<string,Lot>();
        public List<Entry> Journal=new List<Entry>();
        public bool Impairment;
        public int AssetLife; // v1 file compatibility only. No depreciation schedule.
        public decimal Rate=0.12m;
        // Transient state and indexes are rebuilt, never shared between loads.
        public Dictionary<string,decimal> Nrv=new Dictionary<string,decimal>();
        public Dictionary<string,string> MachineJob=new Dictionary<string,string>();
        readonly HashSet<string> ids=new HashSet<string>();
        readonly decimal[] balances=new decimal[Enum.GetValues(typeof(A)).Length];
        public decimal Balance(A a) => balances[(int)a];
        public decimal Cash => Balance(A.Cash);
        public string Id(string source) => source+"#"+(Journal.Count+1);
        public Book(string run,int day)
        {
            if (string.IsNullOrEmpty(run) || day<1) throw new ArgumentException();
            Run=run; First=Day=day;
        }
        public void RestoreIndex()
        {
            ids.Clear();
            Array.Clear(balances,0,balances.Length);
            int last=First;
            foreach(var e in Journal)
            {
                if (e.Day<last || e.Day>Day || !ids.Add(e.Id)) throw new InvalidOperationException("Invalid journal");
                last=e.Day;
                foreach(var line in e.Lines)
                {
                    if (line.Amount<0) throw new InvalidOperationException("Negative line");
                    balances[(int)line.Debit]+=line.Amount;
                    balances[(int)line.Credit]-=line.Amount;
                }
            }
        }
    }
}
