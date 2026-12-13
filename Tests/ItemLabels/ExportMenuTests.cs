using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine.Localization;
using static ProbablyAccountant.L;

// The file boundary is deliberately in memory. Every click goes through
// Mod/Export.cs, including the game's per-mod readback and error handling.
static partial class ModHelper
{
    internal static string Assets;
    internal static bool Localize,Truncate;
    internal static readonly Dictionary<string,byte[]> Data=new Dictionary<string,byte[]>();
    public static string GetModDataFolder(string id)=>@"X:\test\"+id;
    public static byte[] ReadModFileBytes(string id,string file)
    {
        if(id!=Id || !file.StartsWith("Reports/") || Path.GetFileName(file)!=file.Substring(8))
            throw new Exception("Unexpected asset "+file);
        return File.ReadAllBytes(Path.Combine(Assets,Path.GetFileName(file)));
    }
    public static byte[] ReadModDataFileBytes(string id,string file)=>
        Data.TryGetValue(file,out var bytes)?bytes:null;
    public static void WriteModDataFileBytes(string id,string file,byte[] data)
    {
        if(id!=Id || !file.StartsWith("exports/") || Path.GetFileName(file)!=file.Substring(8))
            throw new Exception("Unexpected export "+file);
        Data.Add(file,Truncate?new byte[1]:data);
    }
}

namespace UnityEngine
{
    static class GUIUtility { internal static string systemCopyBuffer; }
}

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        sealed class View
        {
            internal int From,To,Span,Day;
            internal bool Full;
            internal string Page,ExportPath,ExportFormat;
        }
        static View v;
        static Book Book;
        static string notice;
        static readonly List<string> Paragraphs=new List<string>();
        static readonly Dictionary<string,Action> Buttons=new Dictionary<string,Action>();
        static int EntryDay(View view)=>view.Day;
        static void Navigate(string page,Action<View> init) { v.Page=page; init(v); Refresh(); }
        static void Text(string t,int width,bool bold=false)=>Paragraphs.Add(t);
        static void Compact(string t,int width,bool bold=false) { }
        static void Row() { }
        static void End() { }
        static void Shade(bool on) { }
        static void Rule(int width,int height) { }
        static void Button(string title,Action action,int width,bool active=false,int height=34,bool enabled=true)=>
            Buttons.Add(title,enabled?action:null);
        static string Summary(Entry e)=>e.Kind.ToString();
        static string CurrentContract()=>null;
        static NightBudget TodayBudget(out RentPlan plan) { plan=null; return null; }
        static string RentSummary(RentPlan plan)=>"";
        static string BudgetSource(NightBudget n)=>"";
        static string BudgetDetail(NightBudget n,RentPlan p)=>"";
        static string Range(int a,int b)=>a+"-"+b;
        static void Refresh()
        {
            Paragraphs.Clear();
            Buttons.Clear();
            ExportPage();
        }
        static void Show(string page,int lo,int hi,int day=0)
        {
            v=new View{Page=page,From=lo,To=hi,Span=hi-lo+1,Day=day,Full=false};
            OpenExport();
        }
        static void Check(bool ok,string message)
        {
            if(!ok) throw new Exception("Export menu: "+message);
        }
        static byte[] Save(string key,string dates,string suffix,string format)
        {
            int old=ModHelper.Data.Count;
            string state=Storage.Encode(Book,null,null),language=Language;
            Buttons[T(key)]();
            string path=v.ExportPath;
            string root=ModHelper.GetModDataFolder(Id).Replace('\\','/')+"/";
            Check(path!=null && path.StartsWith(root+"exports/D"+dates+"-") && path.EndsWith(suffix) &&
                v.ExportFormat==format && ModHelper.Data.Count==old+1 &&
                Paragraphs.Contains(T("exportDone",format,path)),key+" dates or format");
            Check(Storage.Encode(Book,null,null)==state && Language==language,"state mutated by "+key);
            return ModHelper.Data[path.Substring(root.Length)];
        }
        internal static void TestExports(string assets,Locale zh,Locale en)
        {
            ModHelper.Assets=assets;
            ModHelper.Localize=true;
            foreach(string setting in new[]{"Auto","English","简体中文","Auto"})
            {
                Language=setting;
                ModHelper.Selected=setting=="Auto" && ModHelper.Data.Count==0?zh:en;
                ItemNames.Prepare();
                Book=new Book("menu",2);
                Book.Opening(A.Cash,50);
                Show("journal",2,2);
                Check(Buttons[T("exportFullPdf")]==null && !Buttons.ContainsKey(T("exportSelected")) &&
                    Paragraphs.Contains(T("exportNoPdf")),"first close unavailable");
                Save("exportEverything","2-2",".xlsx","Excel");
                Book.Close(2,50);
                Book.Buy(Book.Id("buy"),5,new Part("item/7/unit","unit"));
                Book.Close(3,45);
                Book.Sell(Book.Id("sale"),12,new Part("item/7/unit","unit"));
                Show("journal",4,4);
                Save("exportLive","4-4",".xlsx","Excel");
                var prior=Save("exportPriorPdf","3-3",".pdf","PDF");
                Save("exportEverything","2-4",".xlsx","Excel");
                var all=Save("exportFullPdf","2-3",".pdf","PDF");
                Save("exportOne","4-4",".csv","CSV");
                Buttons[T("copyFolder")]();
                Check(UnityEngine.GUIUtility.systemCopyBuffer==ModHelper.GetModDataFolder(Id)+@"\exports",
                    "copy directory only");
                Show("voucher",2,4,3);
                Save("exportSelected","3-3",".xlsx","Excel");
                Check(Save("exportPdf","3-3",".pdf","PDF").SequenceEqual(prior),"day matches yesterday");
                Show("lots",3,3);
                Check(!Buttons.ContainsKey(T("exportSelected")) &&
                    Save("exportFullPdf","2-3",".pdf","PDF").SequenceEqual(all),"stock uses all dates");
                Show("reports",2,3);
                Check(Save("exportPdf","2-3",".pdf","PDF").SequenceEqual(all),"period matches full close");
                ModHelper.Truncate=true;
                Buttons[T("exportSelected")]();
                Check(v.ExportPath==null && !Buttons.ContainsKey(T("copyFolder")) &&
                    Paragraphs.Contains(T("exportError")),"short write cannot announce success");
                ModHelper.Truncate=false;
                Book.Close(4,57);
                Book.ResumeAfterGap(8);
                Show("journal",8,8);
                Check(Buttons[T("exportPriorPdf")]==null && Paragraphs.Contains(T("exportNoYesterday",4)),
                    "do not substitute a different day for yesterday");
                Show("reports",5,7);
                Check(Buttons[T("exportPdf")]==null && Buttons[T("exportFullPdf")]!=null &&
                    Paragraphs.Contains(T("exportPdfMissing")),"selected dates have no closes");
                int count=ModHelper.Data.Count;
                Buttons[T("exportOne")]();
                Check(v.ExportPath==null && ModHelper.Data.Count==count && Paragraphs.Contains(T("exportNone")),
                    "empty journal does not create a file");
            }
            Console.WriteLine("PASS: export menu in automatic and explicit Chinese/English, date scopes, readback and gaps.");
        }
    }
}
