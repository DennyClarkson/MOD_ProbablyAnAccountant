using System;
using System.Globalization;
using System.Linq;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        // An individual voucher really belongs to its event day. Stock cards,
        // settings and the archive have no selected period of their own.
        static void OpenExport()
        {
            int from=v.From, to=v.To, span=v.Span;
            int day=EntryDay(v);
            if(day!=0)
            {
                from=to=day;
                span=1;
            }
            else if(v.Page=="lots" || v.Page=="lotCard" || v.Page=="history" || v.Page=="notes")
            {
                from=Book.First; to=Book.Day; span=to-from+1;
            }
            if(to<from && from==Book.Day) to=from;
            Navigate("exportBook",x=>{x.From=from;x.To=to;x.Span=span;});
        }

        enum ExportType { Journal, Workbook, Statements }

        static void ExportPage()
        {
            bool valid=v.From>0 && v.From<=v.To && v.To<=Book.Day;
            bool same=valid && v.From==Book.First && v.To==Book.Day;
            bool todayOnly=valid && v.From==Book.Day;
            int last=Book.LastClose(Book.Day-1)?.Seal.Day??0;
            Text(T("exportPrompt"),900,true);
            void Options(bool all)
            {
                bool today=!all && todayOnly;
                int from=all?Book.First:v.From,to=all?Book.Day:v.To;
                bool available=all || valid;
                bool canPrint=available && (today?Book.IsClosed(Book.Day-1):
                    (Book.LastClose(Math.Min(to,Book.Day-1))?.Seal.Day??0)>=from);
                bool selected=all?(same || todayOnly || !valid):!today;
                Row(); if(selected) Shade(true);
                Compact(T(all?"everyDate":"exportRange"),149,true);
                Compact(available?Range(from,to):T("noClose"),241);
                Button(T(all?"exportEverything":today?"exportLive":"exportSelected"),
                    ()=>Export(all,ExportType.Workbook),228,selected,height:42,enabled:available);
                Button(T(today?"exportPriorPdf":all?"exportFullPdf":"exportPdf"),
                    ()=>Export(all,ExportType.Statements),252,height:42,enabled:canPrint);
                End();
            }
            if(!same) Options(false);
            Options(true);
            Row();
            Compact(T("exportJournal"),149,true);
            Compact(valid?Range(v.From,v.To):T("noClose"),241);
            Button(T("exportOne"),()=>Export(false,ExportType.Journal),228,height:38,enabled:valid);
            End();
            Rule(892,1);
            if(v.ExportPath!=null)
            {
                Text(T("exportDone",v.ExportFormat,v.ExportPath),892,true);
                Row();
                Button(T("copyFolder"),CopyFolder,280);
                Compact(T("pasteFolder"),596);
                End();
                Rule(892,1);
            }
            if(notice!=null) {Text(notice,892,true);notice=null;}
            if(last==0) Text(T("exportNoPdf"),892,true);
            else if(todayOnly && last==Book.Day-1) Text(T("exportToday"),892,true);
            else if(todayOnly) Text(T("exportNoYesterday",last),892,true);
            else if(valid && (Book.LastClose(v.To)?.Seal.Day??0)<v.From)
                Text(T("exportPdfMissing"),892,true);
            else Text(T("exportFee",last),892);
            Text(T("exportPackage"),892);
            Text(T("exportBasis",Book.Day),892);
            Text(T("exportScope"),892);
        }

        static void CopyFolder()
        {
            if(v.ExportPath==null) return;
            try
            {
                string folder=v.ExportPath.Substring(0,v.ExportPath.LastIndexOf('/'));
                UnityEngine.GUIUtility.systemCopyBuffer=folder.Replace('/','\\');
                notice=T("folderCopied");
            }
            catch(Exception) { notice=T("copyFailed"); }
            Refresh();
        }

        static string TodayTerms()
        {
            string lease=CurrentContract();
            if(lease==null) return null;
            var night=TodayBudget(out var plan);
            if(plan!=null) lease+="  "+RentSummary(plan);
            if(night!=null && night.Rate.HasValue) lease+="  "+BudgetDetail(night,plan)+"  "+BudgetSource(night);
            else if(night!=null && night.NoServicePayment) lease+="  "+T("planNoPayment");
            return lease+"  "+T("apNext",T(Main.Impair?"apEnabled":"apDisabled"),Main.Rate);
        }

        static void Export(bool all,ExportType kind)
        {
            v.ExportPath=null;
            int from=all?Book.First:v.From,to=all?Book.Day:v.To;
            int span=all?to-from+1:v.Span;
            try
            {
                byte[] Asset(string file)=>ModHelper.ReadModFileBytes(Id,"Reports/"+file);
                byte[] data;
                string suffix;
                switch(kind)
                {
                    case ExportType.Statements:
                        if(from==Book.Day) { from=Book.Day-1; span=1; }
                        to=Math.Min(to,Book.Day-1);
                        if(from<1 || (Book.LastClose(to)?.Seal.Day??0)<from)
                        { notice=T("exportPdfMissing"); Refresh(); return; }
                        data=FinancialPdf.Create(Book,from,to,span,!all && v.Full,key=>Lookup("zh",key),
                            key=>Lookup("en",key),Asset("ShopLedger.ttf"));
                        suffix=".pdf"; v.ExportFormat="PDF";
                        break;
                    case ExportType.Workbook:
                        data=ReportExport.Workbook(Book,from,to,span,!all && v.Full,key=>T(key),Summary,Asset,
                            key=>ItemNames.At(Book,key),TodayTerms(),
                            (key,i)=>ItemNames.At(Book,key,i));
                        suffix=".xlsx"; v.ExportFormat="Excel";
                        break;
                    default:
                        if(!Book.Entries(from,to).Any()) { notice=T("exportNone"); Refresh(); return; }
                        data=LedgerCsv.Export(Book,from,to,key=>T(key),Summary);
                        suffix=".csv"; v.ExportFormat="CSV";
                        break;
                }
                string file="exports/D"+from+"-"+to+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff",CultureInfo.InvariantCulture)+suffix;
                ExportWriter.SaveOne(file,data,(path,bytes)=>ModHelper.WriteModDataFileBytes(Id,path,bytes),
                    path=>ModHelper.ReadModDataFileBytes(Id,path));
                v.ExportPath=ModHelper.GetModDataFolder(Id).Replace('\\','/')+"/"+file;
            }
            catch(ExcelBook.LimitException) { notice=T("exportBig"); }
            catch(Exception ex) { notice=T("exportError"); Main.Warn(ex.Message); }
            Refresh();
        }
    }
}
