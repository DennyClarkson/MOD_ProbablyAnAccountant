using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace ProbablyAccountant
{
    // One typed table per section of the current book. Excel is the normal
    // bundle. Tests also read the same rows through the legacy CSV encoder.
    internal sealed partial class ReportExport
    {
        internal static IEnumerable<KeyValuePair<string,byte[]>> Files(Book book,int from,int to,int span,bool full,
            Func<string,string> translate,Func<Entry,string> summary,Func<string,string> lotName=null,string liveTerms=null,
            Func<string,int,string> itemAt=null)
        {
            if(book==null || translate==null || summary==null) throw new ArgumentNullException();
            if(from<1 || from>to || to>book.Day) throw new ArgumentOutOfRangeException(nameof(from));
            return new ReportExport(book,from,to,span,full,translate,summary,lotName,liveTerms,itemAt).CsvFiles();
        }

        readonly Book book;
        readonly int from,to,cutoff,shift;
        readonly Func<string,string> translate,lotName;
        readonly Func<Entry,string> summary;
        readonly string liveTerms;
        readonly Func<string,int,string> itemAt;
        readonly Report current,prior;
        readonly Comparison comparison;
        readonly Dictionary<string,string> labels=new Dictionary<string,string>(StringComparer.Ordinal);
        static readonly A[] Accounts=(A[])Enum.GetValues(typeof(A));
        static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
        ReportExport(Book book,int from,int to,int span,bool full,Func<string,string> translate,
            Func<Entry,string> summary,Func<string,string> lotName,string liveTerms,Func<string,int,string> itemAt)
        {
            this.itemAt=itemAt;
            this.book=book; this.from=from; this.to=to;
            this.translate=translate; this.summary=summary; this.lotName=lotName; this.liveTerms=liveTerms;
            cutoff=Math.Min(to,book.Day-1);
            var window=new ReportWindow(book,from,cutoff,span,full);
            current=window.Current;
            prior=window.Prior;
            shift=window.Shift;
            comparison=Navigation.Compare(current,prior);
        }

        string T(string key)
        {
            if(!labels.TryGetValue(key,out string label)) labels[key]=label=translate(key);
            return label;
        }
        string Flag(bool value)=>T(value?"csvYes":"csvNo");
        readonly string[] accounts=new string[Accounts.Length];
        string Account(A a)=>accounts[(int)a]??(accounts[(int)a]=T("a"+a));
        string Status(int day)=>T(day==book.Day?"today":book.IsClosed(day)?"csvClosed":"csvOpen");
        string WithOpening(string status,bool partial)=>partial?
            T("bookFrom")+" "+book.First.ToString(Invariant)+" · "+status:status;
        string Quality(Report p)=>WithOpening(T(p==null || p.Days==0?"apWhynoDays":p.Gap?"coverageGap":
            p.Provisional?"provisional":"verified"),p?.StartsLate==true);
        bool PositionOnly=>current.Expected==0 && book.IsClosed(cutoff);
        string PositionStatus()=>T("closedPositionAt")+" "+cutoff.ToString(Invariant);
        string CompareStatus()=>T(current.Days==0?"noPeriodComparison":
            comparison==Comparison.Ready?"verified":comparison==Comparison.Absent?"chartNoPrior":
            comparison==Comparison.Unequal?"compareLength":comparison==Comparison.Unverified?"compareCheck":
            Navigation.GapDescription(current,prior));
        static string Voucher(int index)=>"V"+(index+1).ToString("D5",Invariant);
        IEnumerable<int> Entries()
        {
            for(int i=book.FirstIndex(from);i<book.Journal.Count && book.Journal[i].Day<=to;i++) yield return i;
        }
        IEnumerable<Report> Periods()
        {
            yield return current;
            if(prior!=null) yield return prior;
        }
        string Side(Report p)=>T(p==current?"current":"prior");
        delegate void Row(params object[] values);
        // A typed stream belongs to the book. Each output format chooses how to
        // encode it. No CSV parsing, guessed numbers or temporary export files.
        internal sealed class TableData
        {
            internal string File;
            internal string[] Headers;
            internal Action<LedgerCsv.Sheet> Rows;
            internal int Number=>int.Parse(File.Substring(0,2),Invariant);
        }
        TableData Table(string file,string columns,Action<Row> rows)=>Sheet(file,columns,s=>rows(s.Row));
        TableData Sheet(string file,string columns,Action<LedgerCsv.Sheet> rows)
        {
            string Heading(string key)=>key.IndexOf('/')<0?T(key):string.Join(" / ",key.Split('/').Select(T));
            return new TableData{File=file,Headers=Array.ConvertAll(columns.Split(' '),Heading),Rows=rows};
        }

        IEnumerable<KeyValuePair<string,byte[]>> CsvFiles()
        {
            using var buffer=new MemoryStream();
            foreach(var table in Tables())
            {
                buffer.SetLength(0);
                using(var writer=new StreamWriter(buffer,new UTF8Encoding(true),4096,true))
                    table.Rows(new LedgerCsv.CsvSheet(writer,table.Headers));
                yield return new KeyValuePair<string,byte[]>(table.File,buffer.ToArray());
            }
        }

        internal static byte[] Workbook(Book book,int from,int to,int span,bool full,
            Func<string,string> translate,Func<Entry,string> summary,Func<string,byte[]> asset,
            Func<string,string> lotName=null,string liveTerms=null,Func<string,int,string> itemAt=null)
        {
            if(book==null || translate==null || summary==null) throw new ArgumentNullException();
            if(from<1 || from>to || to>book.Day) throw new ArgumentOutOfRangeException(nameof(from));
            var set=new ReportExport(book,from,to,span,full,translate,summary,lotName,liveTerms,itemAt);
            return ExcelBook.Build(set.Tables().ToArray(),set.T,from,to,book.Day,set.current.Days>0 || set.PositionOnly?set.cutoff:0,asset);
        }

        IEnumerable<TableData> Tables()
        {
            var index=new List<object[]>();
            string Name(string file,string title,string basis,bool compare=false)
            {
                string name=file+".csv";
                bool live=basis=="xSnapshot", working=basis=="xWorking";
                bool closed=basis=="xSealed";
                int? first=live?book.Day:working || closed && current.Expected>0?(int?)from:null;
                bool position=file=="05-statements" && PositionOnly;
                int? last=live?book.Day:working?to:cutoff>=book.First && (!closed || current.Expected>0 || position)?(int?)cutoff:null;
                index.Add(new object[]{name,T(title),T(basis),first,last,closed?current.Days:(int?)null,
                    position?PositionStatus():closed?Quality(current):null,compare?prior?.From:null,
                    compare?prior?.To:null,compare?CompareStatus():null});
                return name;
            }
            yield return Sheet(Name("01-journal","journal","xWorking"),string.Join(" ",LedgerCsv.Columns),
                s=>LedgerCsv.Journal(s,book,from,to,T,summary));
            yield return Sheet(Name("02-general-t","xGeneral","xWorking"),
                "date csvOrder voucher csvLine csvDebit csvDr csvCredit csvCr csvItem csvStatus csvSummary csvEstimate csvMissing",General);
            yield return Sheet(Name("03-accounts","tDaily","xWorking"),
                "subject xRow date voucher tCounter csvDr csvCr csvItem csvStatus begin/debit begin/credit debit credit end/debit end/credit xIssues xEstimates",AccountsT);
            yield return Table(Name("04-trial","trial","xSealed",true),
                "historyPeriod xFrom xTo quality subject begin debit credit end xActivity",Trial);
            yield return Table(Name("05-statements","statements","xSealed",true),
                "reports metric current prior diff xComparison current/quality prior/quality",Statements);
            yield return Table(Name("06-periods","history","xSealed"),
                "historyPeriod xNumber xFrom xTo xClosed xExpected quality csvEstimate chartSales chartGross net historyCash chartFree cashEnd assets liabilities owners",History);
            yield return Table(Name("07-ratios","ratios","xSealed",true),
                "historyPeriod xFrom xTo quality metric xFormula xNumerator xDenominator xResult xUnit xReason xMeaning",Ratios);
            yield return Table(Name("08-daily-means","evidence","xSealed",true),
                "historyPeriod date voucher metric begin end dailyMean csvEstimate csvMissing",Evidence);
            var seal=book.IsClosed(cutoff)?book.LastClose(cutoff).Seal:null;
            var model=Dcf.AtClose(book,seal);
            yield return Table(Name("09-valuation","valuation","xCutoff"),"date metric xResult xUnit xReason",row=>Valuation(row,seal,model));
            yield return Table(Name("10-scenarios","xScenario","xCutoff"),
                "date xScenario xGrowth xMargin xReinvestment xForecastPV xTerminalPV xTerminalShare xEnterprise xExcess xNonOperating aDebt xEquity",
                row=>Scenarios(row,model));
            yield return Table(Name("11-forecast","chartForecast","xCutoff"),
                "date xScenario xWeek chartForecast",row=>Forecast(row,model));
            yield return Table(Name("12-charts","charts","xSealed"),
                "xInterval historyPeriod xFrom xTo quality csvEstimate chartSales chartGross chartNet chartBalance chartOperations chartFree chartStock chartTurn chartAssets chartDebts chartEquity chartProduction chartPower chartGrossPct chartNetPct chartValue csvModel csvRate xLegacyPower",Charts);
            var shop=new ShopTrace(book,from,to);
            yield return Table(Name("13-property","premises","xWorking"),
                "xFrom xTo quality rentStart rentCharge rentPaid xAdjustment rentEnd aShop aDebt xOutlay xFunding xPrincipal aInterest shopCash",
                row=>Property(row,shop));
            yield return Table(Name("14-property-events","shopEntry","xWorking"),
                "date voucher csvStatus csvSummary rentCharge rentPaid xAdjustment rentAfter xOutlay xFunding xPrincipal aInterest csvEstimate csvMissing",
                row=>PropertyEvents(row,shop));
            yield return Table(Name("15-stock","lotCard","xSnapshot"),
                "date csvItem lot xType subject qty cost reserve carrying xUnitCost csvEstimate csvMissing xShellCost xShellReserve xShellNet xInsideCost xInsideReserve xInsideNet",Stock);
            yield return Sheet(Name("16-cost-trace","traceUnit","xWorking"),
                "date voucher csvStatus csvSummary csvItem traceUnit traceCash csvEstimate csvMissing",CostTrace);
            yield return Table(Name("17-checks","review","xSealed",true),
                "historyPeriod xFrom xTo quality xClosed xExpected xGapStart xGapEnd xUnclear xIssues xEstimates corrections csvEstimate csvMissing positionCheck equityCheck discrepancy bridge aSuspense restartCash restartEquity xUnassigned xStockDifference xRemainingBridge xMissingSales xCountBalance xOtherBalance xPartialSales",Checks);
            yield return Table(Name("18-review","reviewWhy","xWorking"),
                "date voucher csvStatus csvKind csvSummary missingShort csvEstimate corrections csvSource csvDetail xLinkedVoucher xSourceFlag xCountNature xReviewGroup",Review);
            yield return Table(Name("19-policy","notes","xWorking"),
                "date voucher csvKind csvStatus policynow rate csvModel csvValue csvEstimate csvMissing",Policy);
            yield return Table(Name("20-notes","apScope","xSnapshot"),"date reports notes",Notes);
            yield return Table(Name("21-overview","overview","xWorking"),
                "xFrom xTo csvStatus quality csvEstimate xRecorded overview metric amount",Overview);
            yield return Sheet(Name("22-production","batchCard","xWorking"),
                "date voucher csvStatus csvSummary xBatch batchPhase csvItem xComponent batchUnits batchCost csvEstimate csvMissing",Production);
            yield return Table("00-index.csv","xFile reports apScope xFrom xTo xClosed quality xPriorStart xPriorEnd xComparison",
                row=>index.ForEach(values=>row(values)));
        }

        void Overview(Row row)
        {
            var s=new ShopSummary(book,from,to,current);
            var a=s.Activity;
            string status=T(s.Open?"today":s.Gap?"coverageGap":"csvClosed");
            string quality=s.Gap && s.Provisional?T("coverageGap")+" · "+T("provisional"):
                T(s.Gap?"coverageGap":s.Provisional?"provisional":s.Open?"open":s.Estimated?"estShort":"verified");
            quality=WithOpening(quality,from<book.First && to>=book.First);
            void Value(string group,string label,decimal? amount)=>
                row(from,to,status,quality,Flag(s.Estimated),s.Days,T(group),T(label),s.Days==0?null:amount);
            Value("overview","shopReceived",s.Moves.Received);
            Value("overview","shopPaid",s.Moves.Paid);
            Value("overview","xUnknownIn",s.Moves.Unknown.Received);
            Value("overview","xUnknownOut",s.Moves.Unknown.Paid);
            Value("overview","cashEnd",s.Cash);
            Value("howProfit","shopSales",s.Revenue);
            Value("howProfit","shopSoldCost",-a[A.Cost]);
            Value("howProfit","shopGross",s.Gross);
            foreach(var account in new[]{A.Expense,A.Rent,A.Interest,A.Loss,A.Depreciation,A.Other})
                if(a[account]!=0) Value("howProfit","a"+account,-a[account]);
            Value("howProfit","net",s.Profit);
            foreach(var effect in s.Differences())
                if(effect.Effect!=0) Value("howCash",effect.Key+(effect.Effect>0?"Up":"Down"),effect.Effect);
            Value("howCash","knownChange",s.CashChange);
        }

        void General(LedgerCsv.Sheet row)
        {
            int day=0,order=0;
            foreach(int i in Entries())
            {
                var e=book.Journal[i];
                if(e.Day!=day) { day=e.Day; order=0; }
                order++;
                if(e.Lines.Count==0) continue;
                string description=summary(e), voucher=Voucher(i);
                for(int j=0;j<e.Lines.Count;j++)
                {
                    var line=e.Lines[j];
                    row.Integer(day); row.Integer(order); row.Text(voucher); row.Integer(j+1);
                    row.Text(Account(line.Debit)); row.Amount(line.Amount);
                    row.Text(Account(line.Credit)); row.Amount(line.Amount);
                    row.Text(line.Item); row.Text(Status(day)); row.Text(description);
                    row.Text(Flag(e.Estimated)); row.Text(Flag(e.ReviewMissing)); row.End();
                }
            }
        }
        void AccountsT(LedgerCsv.Sheet row)
        {
            void Totals(string label,PairedLedger t)
            {
                row.Row(label,T("total"),null,null,null,null,null,null,null,t.Opening.Left,t.Opening.Right,t.Dr,t.Cr,
                    t.Closing.Left,t.Closing.Right,t.Pending,t.Estimates);
            }
            // Only retain the current account's rows. The general ledger's
            // individual pairs already appear in the preceding file.
            var general=new PairedLedger(book,from,to,null,0,1);
            if(!general.Observed) return;
            Totals(T("xGeneral"),general);
            foreach(var item in PairedLedger.ByAccount(book,from,to))
            {
                var a=item.Account;
                var t=item.Ledger;
                string label=Account(a);
                foreach(var line in t.Rows)
                {
                    var e=book.Journal[line.Index];
                    row.Text(label); row.Text(T("tPosted")); row.Integer(e.Day); row.Text(Voucher(line.Index));
                    row.Text(Account(line.Left??line.Right.Value));
                    row.Amount(line.Left.HasValue?(decimal?)line.Line.Amount:null);
                    row.Amount(line.Right.HasValue?(decimal?)line.Line.Amount:null);
                    row.Text(line.Line.Item); row.Text(Status(e.Day)); row.Empty(8); row.End();
                }
                Totals(label,t);
            }
        }
        void Trial(Row row)
        {
            foreach(var p in Periods())
            {
                if(p.Days==0) continue;
                foreach(A a in Accounts)
                    row(Side(p),p.From,p.To,Quality(p),Account(a),p.Opening[a],p.Debit[a],p.Credit[a],p.End[a],p.Activity[a]);
                row(Side(p),p.From,p.To,Quality(p),T("total"),Accounts.Sum(a=>p.Opening[a]),Accounts.Sum(a=>p.Debit[a]),
                    Accounts.Sum(a=>p.Credit[a]),Accounts.Sum(a=>p.End[a]),Accounts.Sum(a=>p.Activity[a]));
            }
        }
    }
}
