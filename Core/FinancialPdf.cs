using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace ProbablyAccountant
{
    // The same sealed windows and line definitions as the in-game reader.
    // A fresh day never becomes a synthetic zero-income statement.
    internal sealed partial class FinancialPdf
    {
        const string Ink=".10 .18 .24", Teal=".055 .32 .33", Muted=".29 .36 .41",
            Rule=".72 .78 .80", Tint=".92 .96 .955", Gold=".61 .39 .16", White="1 1 1";
        const int L=42,R=553,Mid=445;
        readonly PdfDocument pdf;
        readonly Book book;
        readonly Report now,prior;
        readonly Func<string,string> zh,en;
        static readonly string[] Titles={"pdfIncome","pdfPosition","pdfFlow","pdfRatios","pdfTrends","pdfNotes"};
        static readonly CultureInfo Inv=CultureInfo.InvariantCulture;

        internal static byte[] Create(Book book,int from,int to,int span,bool full,
            Func<string,string> zh,Func<string,string> en,byte[] face)
        {
            if(book==null || en==null || zh==null || face==null) throw new ArgumentNullException();
            if(from<1 || from>to || to>book.Day) throw new ArgumentOutOfRangeException(nameof(from));
            var window=new ReportWindow(book,from,Math.Min(to,book.Day-1),span,full);
            if(window.Current.Days==0) throw new InvalidOperationException("No closed days");
            return new FinancialPdf(book,window,zh,en,face).Write();
        }
        FinancialPdf(Book book,ReportWindow window,Func<string,string> zh,Func<string,string> en,byte[] face)
        {
            this.book=book; now=window.Current; prior=window.Prior;
            this.en=en; this.zh=zh; pdf=new PdfDocument(face);
        }
        static string Money(decimal? amount)=>amount.HasValue?
            amount.Value.ToString("#,##0.00;(#,##0.00);0.00",Inv):"-";
        string Z(string key,params object[] args)=>string.Format(Inv,zh(key),args);
        string E(string key,params object[] args)=>string.Format(Inv,en(key),args);
        string Both(string key)=>Z(key)+"   "+E(key);
        string Dates(Report p,bool english)
        {
            string key=p.From==p.To?"pdfOneDay":"pdfDays";
            return english?E(key,p.From,p.To):Z(key,p.From,p.To);
        }
        int AsOf(Report p)=>book.LastClose(p.To).Seal.Day;
        static string Status(Report p)=>p.Gap?"pdfIncomplete":p.Provisional||p.Missing?
            p.Estimated?"pdfBoth":"pdfUncertain":p.Estimated?"pdfEstimate":"pdfClear";
        void Put(double x,double y,string value,double size=10,string color=Ink,bool bold=false,double width=510)=>
            pdf.Text(x,y,value,size,color,bold,false,width);
        void Right(double x,double y,string value,double size=10,string color=Ink,bool bold=false,double width=510)=>
            pdf.Text(x,y,value,size,color,bold,true,width);
        void Line(double y,double weight=.5,string color=Rule)=>pdf.Line(L,y,R,weight,color);

        void Frame(int page)
        {
            pdf.Box(L,34,4,13,Teal);
            Put(L+11,45,Z("pdfShop"),11,Teal,true);
            Put(L+68,45,E("pdfShop"),9,Teal,true);
            Right(R,45,"PROBABLY AN ACCOUNTANT     /     "+now.To.ToString("D3",Inv),8.5,Muted);
            Line(56,1.1,Teal);
            Line(790,.7,Teal);
            Put(L,808,Z("pdfBasis"),8.5,Muted);
            Put(250,808,E("pdfBasis"),8.5,Muted);
            Right(R,808,page.ToString("D2",Inv)+"  /  "+(Titles.Length+1).ToString("D2",Inv),9,Teal,true);
        }
        void Finish(string key)=>pdf.Page(Both(key));
        byte[] Write()
        {
            Cover();
            for(int i=0;i<3;i++) Statement(i);
            Ratios();
            Trends();
            Notes();
            return pdf.Finish(Both("pdfTitle"));
        }
        void Amounts(double y,decimal? left,decimal? right,bool strong=false)
        {
            Right(Mid,y,Money(left),strong?10.5:10,strong?Teal:Ink,strong,96);
            Right(R-6,y,Money(right),strong?10.5:10,strong?Teal:Muted,strong,96);
        }
        void Label(double y,string key,bool bold=false)
        {
            Put(L+6,y,Z(key),10,bold?Teal:Ink,bold,114);
            Put(167,y,E(key),9.2,bold?Teal:Muted,bold,175);
        }
        void Columns(double y,string key)
        {
            Put(L+6,y,Z(key),10,Teal,true);
            Put(167,y,E(key),9.5,Teal,true,175);
            Right(Mid,y,Both("pdfCurrent"),9,Teal,true,96);
            Right(R-6,y,Both("pdfPrior"),9,Teal,true,96);
            Line(y+8,1,Teal);
        }
        void Cover()
        {
            Frame(1);
            Put(L,117,Z("pdfTitle"),32,Ink,true);
            Put(L,152,E("pdfTitle"),22,Teal,true);
            Put(L,186,Dates(now,false)+"     "+Dates(now,true),12,Ink);
            Put(L,208,Both("pdfPrepared"),9.5,Muted);
            Line(233,1.4,Ink);
            Columns(261,"pdfKey");
            void Key(int y,string key,Func<Report,decimal> get,bool shade=false)
            {
                if(shade) pdf.Box(L,y-18,R-L,27,Tint);
                Label(y,key,shade); Amounts(y,get(now),prior==null?null:(decimal?)get(prior),shade);
                if(!shade) Line(y+10);
            }
            Key(292,"aSales",p=>p.Revenue);
            Key(322,"pdfNet",p=>p.Profit,true);
            Key(352,"pdfOperating",p=>p.Operating);
            Key(382,"cashEnd",p=>p.Cash);
            Put(L+6,414,Both("pdfQuality")+"     "+Both(Status(now)),9,Gold,true,490);
            string period=prior==null?Both("pdfNoPrior"):Both("pdfPrior")+"    "+
                Dates(prior,false)+"    "+Dates(prior,true)+"    "+Both(Status(prior));
            Put(L+6,434,period,9,Muted,false,490);
            if(prior!=null && prior.Days!=now.Days) Put(L+6,454,Both("pdfComparable"),9,Gold);
            if(now.StartsLate) Put(L+6,474,Z("pdfShort",book.First)+"    "+E("pdfShort",book.First),9,Gold);
            Put(L,514,Z("pdfIndex"),14,Teal,true);
            Put(184,514,E("pdfIndex"),11,Teal,true);
            Line(526,1,Teal);
            for(int i=0;i<Titles.Length;i++)
            {
                int y=550+i*33;
                Put(L+6,y,Z(Titles[i]),12,Ink,true);
                Put(184,y,E(Titles[i]),11,Muted);
                Right(R-6,y,"0"+(i+2),11,Teal,true);
                Line(y+10);
                pdf.Link(i+2,y-22,y+10);
            }
            Put(L,750,Z("pdfBlanks"),9,Muted);
            Put(L,766,E("pdfBlanks"),9,Muted);
            Finish("pdfTitle");
        }

        void Heading(int page,string key)
        {
            Frame(page);
            Put(L,99,Z(key),22,Ink,true);
            Put(L,123,E(key),14,Teal,true);
            Right(R,98,page.ToString("D2",Inv),25,Gold,true);
            Right(R,122,Both("pdfBack"),8.5,Teal);
            pdf.Link(1,70,128);
        }
        void Span(Report p,double x,bool balance)
        {
            if(p==null)
            {
                Right(x,160,Z("pdfNoPrior"),9,Muted);
                Right(x,174,E("pdfNoPrior"),8.5,Muted);
                return;
            }
            int end=AsOf(p);
            string top=balance?Z("pdfAsOf",end):Dates(p,false);
            string bottom=balance?E("pdfAsOf",end):Dates(p,true);
            if(!balance && Math.Max(pdf.Width(top,8.5),pdf.Width(bottom,8.5))>96)
            {
                top=Both("pdfFrom")+"  D"+p.From.ToString(Inv);
                bottom=Both("pdfTo")+"  D"+p.To.ToString(Inv);
            }
            Right(x,160,top,9.5,Ink,true,96);
            Right(x,174,bottom,8.5,Muted,false,96);
        }

        void Statement(int sheet)
        {
            Heading(sheet+2,Titles[sheet]);
            Put(L+6,160,Z("pdfBasis"),9,Muted);
            Put(L+6,174,E("pdfBasis"),9,Muted);
            Span(now,Mid,sheet==1); Span(prior,R-6,sheet==1);
            Columns(200,"pdfPeriods");
            double y=230;
            bool legacy=now.End[A.Accum]!=0 || now.Depreciation!=0 ||
                (prior?.End[A.Accum]??0)!=0 || (prior?.Depreciation??0)!=0;
            double step=sheet==0?32:sheet==1?(legacy?16.9:18.0):27;
            double stripe=Math.Min(18,step-.5);
            void Band(string key)
            {
                pdf.Box(L,y-13,R-L,stripe,Teal);
                Put(L+6,y,Z(key),9,White,true,110);
                Put(167,y,E(key),9,White,true,270);
                y+=step+2;
            }
            void Row(string label,Func<Report,decimal> read,bool total=false,bool emphasis=false)
            {
                if(total) pdf.Box(L,y-13,R-L,stripe,Tint);
                else if(sheet!=1) Line(y+7,.3);
                Label(y,label,total); Amounts(y,read(now),prior==null?null:(decimal?)read(prior),total);
                if(emphasis) Line(y+6,.9,Teal);
                y+=step;
            }
            foreach(var line in StatementLayout.Sheets[sheet])
            {
                string k=line.Key;
                if((k=="aDepreciation" || k=="aAccum" || k=="fixed") && !legacy) continue;
                if(k=="positionCheck" || k=="discrepancy" || k=="xCountBalance" || k=="xOtherBalance") continue;
                if(k=="restartCash" && now.GapCash==0 && (prior?.GapCash??0)==0) continue;
                if(k=="fUnclassified" && !now.Moves.HasUnknown && prior?.Moves.HasUnknown!=true) continue;
                switch(k)
                {
                    case "aSales": Band("pdfOperations"); break;
                    case "aExpense": Band("pdfOpex"); break;
                    case "aInterest": Band("pdfResult"); break;
                    case "aCash": Band("pdfAssets"); break;
                    case "aPayable": Band("pdfClaims"); break;
                    case "opIn": Band("fOperating"); break;
                    case "invIn": Band("fInvesting"); break;
                    case "finIn": Band("pdfFinancing"); break;
                    case "change": Band("pdfRecon"); break;
                }
                if(k=="xUnassigned")
                {
                    bool counts=now.CountedBalance!=0 || (prior?.CountedBalance??0)!=0;
                    bool other=now.OtherDifference!=0 || (prior?.OtherDifference??0)!=0;
                    Row("pdfBalTotal",p=>p.Liabilities+p.Equity,true,!counts && !other);
                    if(counts) Row("pdfOtherStock",p=>p.CountedBalance);
                    if(other) Row("pdfOtherBalance",p=>p.OtherDifference);
                    // Show the bridge explicitly, without adding suspense to equity.
                    if(counts || other)
                        Row("pdfReconciled",p=>p.Liabilities+p.Equity+p.CountedBalance+p.OtherDifference,true,true);
                    continue;
                }
                Row(Caption(k),line.Read,line.Total || k=="change" || k=="xCurrentDue" || k=="xCurrentAssets",
                    k=="net" || k=="assets" || k=="cashEnd");
            }
            if(y-step>728) throw new InvalidDataException("Report exceeds page");
            Line(737,.6);
            Put(L,753,Both("pdfIncluded"),8.7,Muted);
            Quality();
            Finish(Titles[sheet]);
        }

        void Quality()
        {
            Put(L,771,Both("pdfQuality")+"    "+Both(Status(now)),8.7,Gold,true);
            if(prior!=null) Right(R,771,Both("pdfPrior")+"    "+Both(Status(prior)),8.7,Muted,false,238);
        }

        static string Caption(string key)
        {
            switch(key)
            {
                case "aCost": return "pdfCost";
                case "aRent": return "pdfRent";
                case "aExpense": return "pdfExpense";
                case "expenses": return "pdfOpexSum";
                case "aOther": return "pdfOther";
                case "net": return "pdfNet";
                case "change": return "pdfChg";
                case "fOperating": return "pdfOperating";
                case "fInvesting": return "pdfInvesting";
                case "fFinancing": return "pdfFinance";
                case "restartCash": return "pdfGapCash";
                default: return key;
            }
        }

        void Notes()
        {
            Heading(7,"pdfNotes");
            var checks=new Reconciliation(book,now.From,now.To);
            void Note(int y,string id,string key)
            {
                Line(y-16);
                Put(L,y,id,10,Gold,true);
                Put(L+30,y,Z(key),11,Teal,true);
                Put(205,y,E(key),10.5,Teal,true);
            }
            void Pair(int y,string key,params object[] args)
            {
                Put(L+30,y,Z(key,args),9.6,Ink,false,480);
                Put(L+30,y+15,E(key,args),9,Muted,false,480);
            }
            Note(165,"01","pdfDateTitle");
            Pair(188,"pdfDateZh");
            Pair(224,"pdfCoverage",now.From,now.To,now.Days,book.First);
            Note(280,"02","pdfInventory");
            Pair(303,"pdfInventoryText"); Pair(339,"pdfBase");
            Note(395,"03","pdfLease");
            Pair(418,"pdfLeaseText"); Pair(454,"pdfPower");
            Note(510,"04","pdfStatusTitle");
            Pair(533,"pdfStatusText",checks.Estimates.Count,checks.Issues.Count);
            Pair(569,"pdfSource");
            if(now.UncostedSales>0 || now.PartiallyCostedSales>0)
                Pair(605,"pdfSalesQuality",now.PartiallyCostedSales,now.UncostedSales);
            else Pair(605,"pdfStatusGap");
            Columns(656,"pdfTests");
            void Test(int y,string key,Func<Report,decimal> value)
            {
                Label(y,key); Amounts(y,value(now),prior==null?null:(decimal?)value(prior));
                Line(y+6);
            }
            Test(685,"pdfBalDiff",p=>p.RemainingPosition);
            Test(709,"pdfEquityCheck",p=>p.EquityCheck);
            Test(733,"pdfCashGap",p=>p.CashCheck);
            Test(757,"pdfBridge",p=>p.RemainingBridge);
            Finish("pdfNotes");
        }
    }
}
