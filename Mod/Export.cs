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

        static void ExportPage()
        {
            bool valid=v.From>0 && v.From<=v.To && v.To<=Book.Day;
            bool same=valid && v.From==Book.First && v.To==Book.Day;
            bool todayOnly=valid && v.From==Book.Day;
            bool recommendAll=todayOnly && !same;
            Text(T("exportPrompt"),900,true);
            if(recommendAll) Text(T("exportToday"),892,true);
            if(!same)
            {
                Row(); if(!recommendAll) Shade(true);
                Compact(T("exportRange"),215,true);
                Compact(valid?Range(v.From,v.To):T("noClose"),330);
                Button(T(todayOnly?"exportLive":"exportSelected"),()=>Export(false,true),335,!recommendAll,height:42,enabled:valid);
                End();
            }
            Row(); if(recommendAll || same) Shade(true);
            Compact(T("everyDate"),215,true);
            Compact(Range(Book.First,Book.Day),330);
            Button(T("exportEverything"),()=>Export(true,true),335,!valid || same || recommendAll,height:42);
            End();
            Row();
            Compact(T("exportJournal"),215,true);
            Compact(valid?Range(v.From,v.To):T("noClose"),330);
            Button(T("exportOne"),()=>Export(false,false),335,height:38,enabled:valid);
            End();
            Rule(892,1);
            // Do not move the actions when a long path wraps after writing.
            if(v.ExportPath!=null)
            {
                Text(v.ExportFiles>1?T("exportDone",v.ExportFiles,v.ExportPath):
                    T("exported",v.From,v.To,v.ExportPath),892,true);
                Row();
                Button(T("copyFolder"),CopyFolder,280);
                Compact(T("pasteFolder"),596);
                End();
                Rule(892,1);
            }
            if(notice!=null) {Text(notice,892,true);notice=null;}
            if(v.ExportPath==null || v.ExportFiles>1) Text(T("exportPackage"),892);
            Text(T("exportBasis",Book.Day),892);
            Text(T("exportScope"),892);
            if(todayOnly && Book.IsClosed(Book.Day-1)) Text(T("todayExportBalance",Book.Day-1),892);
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

        static void Export(bool all,bool bundle)
        {
            v.ExportPath=null;
            int from=all?Book.First:v.From,to=all?Book.Day:v.To;
            int span=all?to-from+1:v.Span;
            try
            {
                string stem="exports/D"+from+"-"+to+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff",CultureInfo.InvariantCulture);
                string root=ModHelper.GetModDataFolder(Id).Replace('\\','/')+"/";
                if(bundle)
                {
                    int count=ExportWriter.Save(stem,ReportExport.Files(Book,from,to,span,!all && v.Full,
                        key=>T(key),Summary,key=>ItemNames.At(Book,key),TodayTerms(),(key,i)=>ItemNames.At(Book,key,i)),
                        (path,bytes)=>ModHelper.WriteModDataFileBytes(Id,path,bytes),
                        path=>ModHelper.ReadModDataFileBytes(Id,path));
                    v.ExportFiles=count;
                    v.ExportPath=root+stem+"/00-index.csv";
                }
                else if(!Book.Entries(from,to).Any()) notice=T("exportNone");
                else
                {
                    var data=LedgerCsv.Export(Book,from,to,key=>T(key),Summary);
                    string name=stem+".csv";
                    ModHelper.WriteModDataFileBytes(Id,name,data);
                    byte[] check=ModHelper.ReadModDataFileBytes(Id,name);
                    if(check==null || !check.SequenceEqual(data)) throw new InvalidOperationException("CSV readback");
                    v.ExportFiles=1;
                    v.ExportPath=root+name;
                }
            }
            catch(Exception ex) { notice=T("exportError"); Main.Warn(ex.Message); }
            Refresh();
        }
    }
}
