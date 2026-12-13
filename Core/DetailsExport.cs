using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal sealed partial class ReportExport
    {
        void Property(Row row,ShopTrace s)
        {
            var status=T(s.Gap?"coverageGap":s.Uncertain?"missingShort":to==book.Day?"today":"csvClosed");
            row(from,to,WithOpening(status,from<book.First && to>=book.First),
                s.Opening,s.Expense,s.Paid,s.Adjustment,s.Due,s.Property,s.Debt,s.Outlay,s.Funding,s.Principal,s.Interest,s.TotalCash);
        }
        void PropertyEvents(Row row,ShopTrace s)
        {
            foreach(var move in s.Rows)
            {
                var e=book.Journal[move.Index];
                row(e.Day,Voucher(move.Index),Status(e.Day),summary(e),move.Expense,move.Paid,move.Adjustment,
                    move.Due,move.Outlay,move.Funding,move.Principal,move.Interest,Flag(e.Estimated),Flag(e.Missing));
            }
        }

        void Stock(Row row)
        {
            foreach(var pair in book.Lots.OrderBy(p=>p.Key,StringComparer.Ordinal))
            {
                var lot=pair.Value;
                bool known=!lot.Missing || lot.Cost>0;
                decimal? unit=null;
                if(!lot.Missing && lot.Qty>0 && (lot.Qty>=1 || lot.Net<=decimal.MaxValue*lot.Qty))
                    unit=lot.Net/lot.Qty;
                var shell=known?lot.Shell:null;
                row(book.Day,pair.Key,lotName?.Invoke(pair.Key)??lot.Type,lot.Type,Account(lot.Account),lot.Qty,
                    known?(decimal?)lot.Cost:null,known?(decimal?)lot.Reserve:null,known?(decimal?)lot.Net:null,
                    unit,Flag(lot.HasEstimatedCost),Flag(lot.Missing),shell?.Cost,shell?.Reserve,shell?.Net,
                    lot.Cost-shell?.Cost,lot.Reserve-shell?.Reserve,lot.Net-shell?.Net);
            }
        }

        void CostTrace(LedgerCsv.Sheet row)
        {
            var seen=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            var keys=new System.Collections.Generic.List<string>();
            void Add(string key)
            {
                if(!string.IsNullOrWhiteSpace(key) && seen.Add(key)) keys.Add(key);
            }
            foreach(int i in Entries())
            {
                var e=book.Journal[i];
                if(e.Kind==Kind.Gap || e.Kind==Kind.Seal || e.Kind==Kind.Policy || e.Kind==Kind.Reversal) continue;
                // As in an exact lot search, include depleted lots and nonposting
                // records. A receipt total is not a per-lot or additive cash flow.
                keys.Clear(); seen.Clear();
                foreach(var key in Book.DetailKeys(e)) Add(key);
                foreach(var line in e.Lines) Add(line.Item);
                decimal? cash=null;
                string label=null;
                foreach(string key in keys)
                {
                    if(label==null)
                    {
                        label=summary(e);
                        decimal delta=0;
                        foreach(var line in e.Lines) delta+=line.Delta(A.Cash);
                        if(delta!=0 || e.Kind==Kind.Buy || e.Kind==Kind.Sell) cash=delta;
                    }
                    row.Integer(e.Day); row.Text(Voucher(i)); row.Text(Status(e.Day)); row.Text(label); row.Text(key);
                    row.Amount(book.TraceCost(i,key)); row.Amount(cash);
                    row.Text(Flag(e.Estimated)); row.Text(Flag(e.ReviewMissing)); row.End();
                }
            }
        }

        // Each stage appears once, on its own posting date. A cutoff inside
        // the job must not import an earlier input or a later completion.
        void Production(LedgerCsv.Sheet row)
        {
            foreach(int i in Entries())
            {
                var e=book.Journal[i];
                var stage=ProductionCard.Read(e);
                if(stage==null) continue;
                string label=summary(e),id=Voucher(i),status=Status(e.Day);
                foreach(var p in stage.Parts)
                {
                    string name=p.Label!=null?T(p.Label):itemAt?.Invoke(p.Key,i)??p.Key;
                    row.Integer(e.Day); row.Text(id); row.Text(status); row.Text(label);
                    row.Text(stage.Job); row.Text(T(stage.Phase)); row.Text(p.Key); row.Text(name);
                    row.Text(p.Units); row.Amount(p.Amount);
                    row.Text(Flag(e.Estimated)); row.Text(Flag(e.ReviewMissing)); row.End();
                }
            }
        }

        void Checks(Row row)
        {
            foreach(var p in Periods())
            {
                var r=new Reconciliation(book,p.From,p.To);
                decimal? Read(decimal value)=>p.Days==0?null:(decimal?)value;
                row(Side(p),p.Expected>0?(int?)p.From:null,p.Expected>0?(int?)p.To:null,Quality(p),p.Days,p.Expected,
                    r.FirstMissing==0?null:(int?)r.FirstMissing,r.LastMissing==0?null:(int?)r.LastMissing,
                    r.FirstUnclearSeal,r.Issues.Count,r.Estimates.Count,r.Corrections.Count,
                    p.Days==0?null:Flag(p.Estimated),p.Days==0?null:Flag(p.Missing),Read(p.PositionCheck),Read(p.EquityCheck),Read(p.CashCheck),Read(p.BridgeCheck),
                    Read(p.End[A.Suspense]),Read(p.GapCash),Read(p.GapEquity),Read(-p.End[A.Suspense]),
                    Read(p.StockDifference),Read(p.RemainingBridge),p.Days>0?(int?)p.UncostedSales:null,
                    Read(p.CountedBalance),Read(p.OtherDifference),p.Days>0?(int?)p.PartiallyCostedSales:null);
            }
        }
        void Review(Row row)
        {
            foreach(int i in Entries())
            {
                var e=book.Journal[i];
                bool pending=Reconciliation.Pending(e),estimated=Reconciliation.Estimate(e),corrected=Reconciliation.Correction(e);
                if(pending || estimated || corrected || StockEvidence.Group(e))
                    row(e.Day,Voucher(i),Status(e.Day),T("k"+e.Kind),summary(e),Flag(pending),Flag(estimated),Flag(corrected),
                        e.Id,e.Item,e.RelatedVoucher>0?Voucher(e.RelatedVoucher-1):null,Flag(e.Missing),
                        pending || StockEvidence.Group(e)?T(Reconciliation.Reason(e)):null,
                        pending?T(Reconciliation.Filters[Reconciliation.Category(e)]):null);
            }
        }

        void Policy(Row row)
        {
            foreach(int i in Entries())
            {
                var e=book.Journal[i];
                bool seal=e.Kind==Kind.Seal;
                if(!seal && e.Kind!=Kind.Policy) continue;
                row(e.Day,Voucher(i),T("k"+e.Kind),Status(e.Day),Flag(e.Impairment),seal?100*e.Rate:(decimal?)null,
                    seal?(int?)e.Model:null,e.Valuation,Flag(e.Estimated),Flag(e.Missing));
            }
        }
        void Notes(Row row)
        {
            void Section(string name,params string[] keys)
            {
                foreach(string key in keys) row(null,T(name),T(key));
            }
            Section("apScope","xScopeNote","xSignNote","apBoundary","apMean","reviewFlags","traceCostHelp");
            Section("apMeasurement","apOpening","apCosts","apImpair","apStamps","apProduction","growthPolicy","basePolicy",
                "leasePolicy","apMortgage");
            Section("apLimits","apLimitsPower","apLimitsOther");
            Section("apMethod","apSampleRule","apTrend","apFCFF","apInvestment","apReserve","apLoan","reclassModel",
                "rewardModel","investmentModel");
            row(book.Day,T("policynow"),Flag(book.Impairment));
            row(book.Day,T("rate"),100*book.Rate);
            if(!string.IsNullOrWhiteSpace(liveTerms)) row(book.Day,T("apSettings"),liveTerms);
        }
    }
}
