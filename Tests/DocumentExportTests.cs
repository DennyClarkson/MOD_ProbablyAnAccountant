using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace ProbablyAccountant
{
    internal static class DocumentExportTests
    {
        static void Check(bool ok,string name)
        {
            if(!ok) throw new Exception("Document export: "+name);
        }
        static void Reject<T>(Action action,string name) where T:Exception
        {
            try { action(); }
            catch(T) { return; }
            throw new Exception("Document export accepted "+name);
        }
        static byte[] Read(string name)=>File.ReadAllBytes(Path.Combine("Reports",name));
        static Dictionary<string,string> Table(string code)=>
            File.ReadLines(Path.Combine("Localization",code+".csv"))
                .Where(x=>x.IndexOf(',')>0).Select(x=>x.Split(new[]{','},2))
                .ToDictionary(x=>x[0],x=>x[1].Replace("\\n","\n"));
        static readonly Dictionary<string,string> Zh=Table("zh"),En=Table("en");
        static byte[] Statements(Book b,int first,int last,int span)=>
            FinancialPdf.Create(b,first,last,span,false,k=>Zh[k],k=>En[k],Read("ShopLedger.ttf"));

        static void Pdf(Book b)
        {
            PdfTrendTests.Run();
            var glyphs=new Dictionary<char,(int Code,int Width)>();
            TrueType.Read(Read("ShopLedger.ttf"),glyphs);
            string Encoded(string s)=>string.Concat(s.Select(c=>glyphs[c].Code.ToString("X4",CultureInfo.InvariantCulture)));
            var pdf=Statements(b,2,b.Day,1);
            Check(pdf.SequenceEqual(Statements(b,2,2,1)),"today excluded from the PDF");
            var text=Encoding.ASCII.GetString(pdf);
            Check(text.StartsWith("%PDF-1.7") && text.EndsWith("%%EOF\n") &&
                Regex.Matches(text,@"/Type /Page ").Count==7 && Regex.Matches(text,@"/Subtype /Link ").Count==12 &&
                text.Contains("/Outlines ") && text.Contains("/ToUnicode ") && text.Contains("/FontFile2 ") &&
                !text.Contains("/JavaScript") && !text.Contains("/URI ") && !text.Contains("private-run"),
                "seven pages, links, embedded searchable font and no external actions");
            foreach(var ratio in new Report(b,2,2).Ratios())
                foreach(var dict in new[]{Zh,En})
                    Check(text.Contains(Encoded(dict["apName"+ratio.Key])) &&
                        text.Contains(Encoded(dict["apFormula"+ratio.Key])),"ratio and formula "+ratio.Key);
            Check(text.Contains(Encoded("33.33%")) && text.Contains(Encoded("No positive sales")) &&
                text.Contains(Encoded("D2")) && !text.Contains(Encoded("D3")),
                "current margin, reason for missing prior margin and only the closed date");
            var twoDays=Encoding.ASCII.GetString(Statements(b,1,2,2));
            Check(twoDays.Contains(Encoded("D1")) && twoDays.Contains(Encoded("D2")) &&
                twoDays.Contains(Encoded("Period total     5.00")) && twoDays.Contains(Encoded("Closing balance     105.00")),
                "the two-day chart reports flows and ending balance");
            int pos=int.Parse(Regex.Match(text,@"startxref\n(\d+)").Groups[1].Value,CultureInfo.InvariantCulture);
            Check(text.Substring(pos,5)=="xref\n","startxref");
            var refs=Regex.Matches(text.Substring(pos),@"(?m)^(\d{10}) 00000 n ");
            for(int i=0;i<refs.Count;i++)
            {
                int offset=int.Parse(refs[i].Groups[1].Value,CultureInfo.InvariantCulture);
                string id=(i+1)+" 0 obj\n";
                Check(text.Substring(offset,id.Length)==id,"object location "+i);
            }
            Check(refs.Count>20,"complete object index");
            Reject<InvalidOperationException>(()=>Statements(b,b.Day,b.Day,1),"a day without a close");
            var legacy=new Book("longest",1);
            legacy.Opening(A.Cash,2147483647m);
            legacy.Opening(A.Equipment,1200m);
            legacy.Post("legacy",A.Depreciation,A.Accum,10);
            legacy.BaseReceipt(legacy.Id("inventory.in"),new Part("item/2/gem","gem"),8);
            legacy.Close(1,legacy.Cash-8);
            var p=new Report(legacy,1,1);
            Check(p.CountedBalance==8 && p.OtherDifference==-8 && p.PositionCheck==0 &&
                Statements(legacy,1,1,1).Length>50000,"legacy depreciation plus offsetting differences");
            legacy.ResumeAfterGap(5);
            legacy.Opening(A.Cash,100);
            legacy.Sell("no-cost",4);
            legacy.Close(5,110);
            var gap=Encoding.ASCII.GetString(Statements(legacy,1,5,5));
            Check(gap.Contains(Encoded(En["apWhyunverified"])) && gap.Contains(Encoded(Zh["pdfGaps"])),
                "incomplete period blocks ratios and explains breaks in the chart");
            Check(Encoding.ASCII.GetString(Statements(legacy,5,5,1)).Contains(Encoded(En["pdfNoPoints"])),
                "no line for a new opening alone");
            var tiny=new Book("tiny",1);
            tiny.Opening(A.Cash,100);
            tiny.Opening(A.Payable,-1e-28m);
            tiny.Opening(A.Raw,1e-28m);
            tiny.Post("cost",A.Cost,A.Debt,10);
            tiny.Close(1,100);
            var ratios=new Report(tiny,1,1).Ratios().ToDictionary(x=>x.Key);
            foreach(string key in new[]{"turnover","currentRatio","quick"})
                Check(!ratios[key].Value.HasValue && ratios[key].Reason=="range","tiny denominator "+key);
            Check(!Ratio.Divide(1e-28m,100).HasValue && Ratio.Divide(0,100)==0 &&
                new Ratio("netMargin","pct",1e27m,1,"").Reason=="range" &&
                Encoding.ASCII.GetString(Statements(tiny,1,1,1)).Contains(Encoded(En["apWhyrange"])),
                "underflow, real zero and percentage overflow");
            var noClose=new Book("empty",1);
            Reject<InvalidOperationException>(()=>Statements(noClose,1,1,1),"empty statement");
            Reject<InvalidDataException>(()=>FinancialPdf.Create(b,1,2,2,false,k=>Zh[k],k=>En[k],new byte[32]),
                "bad face resource");
            var face=new PdfDocument(Read("ShopLedger.ttf"));
            foreach(var dict in new[]{Zh,En})
                foreach(var pair in dict.Where(x=>Regex.IsMatch(x.Key,"^(pdf|apName|apFormula|apWhy|apUnit)")))
                    Check(face.Width(pair.Value,10)>0,"bilingual coverage "+pair.Key);
        }

        static void Workbook(Book b,Dictionary<string,string> lang)
        {
            const string tricky="=SUM(1,2) & <tag> \"quoted\" _x000D_ \u0001\n汉字";
            string T(string key)=>lang[key];
            byte[] Make(string label)=>ReportExport.Workbook(b,1,b.Day,b.Day,false,T,e=>label,Read);
            var bytes=Make(tricky);
            using var zip=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read);
            var parts=new Dictionary<string,XmlDocument>();
            foreach(var entry in zip.Entries)
            {
                Check(entry.FullName.EndsWith(".xml") || entry.FullName.EndsWith(".rels"),"XML-only workbook");
                var doc=new XmlDocument{XmlResolver=null};
                using var stream=entry.Open();
                doc.Load(stream);
                parts.Add(entry.FullName,doc);
                Check(!doc.OuterXml.Contains("TargetMode=\"External\""),"no external links");
            }
            XmlDocument Tab(int i)=>parts["xl/worksheets/sheet"+(i+1)+".xml"];
            XmlElement Cell(int i,string addr)=>(XmlElement)Tab(i).SelectSingleNode("//*[@r='"+addr+"']");
            string Value(int i,string addr)=>Cell(i,addr)?["v"]?.InnerText;
            var tabs=parts["xl/workbook.xml"].GetElementsByTagName("sheet").OfType<XmlElement>().ToArray();
            var labels=tabs.Select(s=>s.GetAttribute("name")).ToArray();
            Check(labels.Distinct(StringComparer.OrdinalIgnoreCase).Count()==23 && labels[0]==T("xl0") &&
                labels[1]=="21 "+T("xl21") && labels[2]=="05 "+T("xl5") &&
                labels.All(s=>s.Length<=31) && parts.Count==29,"sheet count, order and names");
            var links=Tab(0).GetElementsByTagName("hyperlink").OfType<XmlElement>().ToArray();
            Check(links.Length==22 && labels.Skip(1).All(label=>links.Any(l=>l.GetAttribute("location")=="'"+label+"'!B2")),
                "contents links");
            for(int i=1;i<=22;i++)
            {
                var page=Tab(i);
                Check(page.GetElementsByTagName("f").Count==0 && page.GetElementsByTagName("pane").Count==1 &&
                    page.GetElementsByTagName("pageSetup").Count==1 &&
                    page.GetElementsByTagName("hyperlink")[0].Attributes["location"].Value=="'"+labels[0]+"'!B2" &&
                    !Cell(i,"B2").InnerText.Contains("{"),"frozen panes, back link and literal data "+i);
            }
            Check(Tab(0).GetElementsByTagName("f").Count==4 && Value(0,"C5")=="15" && Value(0,"E5")=="11" &&
                Value(0,"G5")=="104" && Value(0,"I5")=="4" && Cell(0,"I5")["f"].InnerText.StartsWith("'"+labels[1]+"'!J"),
                "overview formulas have the same cached values including today's payment");
            Check(Cell(1,"H6").GetAttribute("t")=="inlineStr" &&
                Cell(1,"H6").InnerText==tricky.Replace("_x000D_","_x005F_x000D_").Replace("\u0001","_x0001_") &&
                Cell(1,"D6").InnerText=="V00001" && Value(1,"L6")=="100" && Value(1,"P7")=="-10" &&
                Cell(1,"L6").GetAttribute("t")=="" && Tab(1).GetElementsByTagName("autoFilter").Count==1,
                "escaped text, typed debit and signed cash");
            Check(Value(5,"D6")=="15" && Value(5,"D17")=="5" && Value(19,"G6")=="0.12",
                "statements use closed days, rate is a fraction");
            Reject<ExcelBook.LimitException>(()=>Make(new string('a',32768)),"overflowing Excel cell");
        }

        internal static void Run()
        {
            var b=new Book("private-run",1);
            b.Opening(A.Cash,100);
            var part=new Part("item/2/widget","widget");
            b.Buy("purchase",10,part);
            b.Close(1,b.Cash);
            b.Sell("sale",15,part);
            b.Close(2,b.Cash);
            b.Post("today",A.Expense,A.Cash,1,Flow.Operating);
            var before=Storage.Encode(b,null,null);
            var original=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("fr-FR");
                Pdf(b);
                Workbook(b,Zh); Workbook(b,En);
            }
            finally { CultureInfo.CurrentCulture=original; }
            Check(before==Storage.Encode(b,null,null),"exports are read-only");
            var files=new Dictionary<string,byte[]>();
            byte[] Get(string name)=>files.TryGetValue(name,out byte[] contents)?contents:null;
            void Save(string name,byte[] data)=>files.Add(name,data);
            var sample=new byte[]{1,2,3};
            ExportWriter.SaveOne("one.pdf",sample,Save,Get);
            Reject<IOException>(()=>ExportWriter.SaveOne("one.pdf",sample,Save,Get),"overwrite");
            Reject<IOException>(()=>ExportWriter.SaveOne("short.xlsx",sample,(n,d)=>Save(n,new byte[]{1}),Get),
                "truncated write");
            Reject<IOException>(()=>ExportWriter.SaveOne("lost.pdf",sample,(n,d)=>{},Get),"lost write");
            Console.WriteLine("PASS: bilingual PDF and Excel, closed periods, cached values, inert text and single-file readback.");
        }
    }
}
