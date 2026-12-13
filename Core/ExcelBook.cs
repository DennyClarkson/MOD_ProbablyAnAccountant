using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace ProbablyAccountant
{
    // Library-free SpreadsheetML for the Unity player. Write a row at a time
    // directly into the compressed part. Only the final package is persisted.
    internal sealed partial class ExcelBook
    {
        internal sealed class LimitException : Exception { }
        const string Main="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string Rel="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string Package="http://schemas.openxmlformats.org/package/2006/relationships";
        const string Content="application/vnd.openxmlformats-officedocument.spreadsheetml.";
        static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        static readonly int[] Order={0,21,5,6,1,2,3,4,22,15,16,13,14,7,8,9,10,11,12,17,18,19,20};
        readonly string[] names=new string[Order.Length];
        readonly Func<string,string> T;
        readonly int from,to,day,cutoff;
        readonly ZipArchive archive;
        readonly Dictionary<string,(int Row,decimal Amount)> headlines=new Dictionary<string,(int,decimal)>();
        string Format(string key,params object[] args)=>string.Format(Inv,T(key),args);

        internal static byte[] Build(ReportExport.TableData[] tables,Func<string,string> translate,
            int from,int to,int day,int cutoff,Func<string,byte[]> asset)
        {
            if(asset==null) throw new ArgumentNullException(nameof(asset));
            using var buffer=new MemoryStream();
            using(var archive=new ZipArchive(buffer,ZipArchiveMode.Create,true))
            {
                var book=new ExcelBook(archive,translate,from,to,day,cutoff);
                book.PackageParts(asset);
                // The index comes last in the source stream. Its links can
                // reference the actual row of each result, including net loss.
                if(!tables.Select(t=>t.Number).OrderBy(i=>i).SequenceEqual(Enumerable.Range(0,Order.Length)))
                    throw new InvalidDataException("Incomplete workbook");
                foreach(var table in tables) book.WriteSheet(table);
            }
            return buffer.ToArray();
        }

        ExcelBook(ZipArchive archive,Func<string,string> translate,int from,int to,int day,int cutoff)
        {
            this.archive=archive; this.from=from; this.to=to; this.day=day; this.cutoff=cutoff; T=translate;
            foreach(int i in Order)
            {
                names[i]=(i==0?"":i.ToString("D2",Inv)+" ")+T("xl"+i.ToString(Inv));
                if(names[i].Length>31 || names[i].IndexOfAny(new[]{'[',']','/','\\','?',':','*'})>=0)
                    throw new InvalidDataException("Invalid worksheet name");
            }
        }

        static string Column(int index)
        {
            string label="";
            for(;index>0;index=(index-1)/26) label=(char)('A'+(index-1)%26)+label;
            return label;
        }

        // Excel reserves _xHHHH_ even inside plain text. Preserve literal
        // escape-like item IDs and never emit user text as a formula or URL.
        static string Xml(string text)
        {
            if(string.IsNullOrEmpty(text)) return "";
            if(text.Length>32767) throw new LimitException();
            StringBuilder s=null;
            for(int i=0;i<text.Length;i++)
            {
                char c=text[i];
                string code=null;
                if(c=='&') code="&amp;";
                else if(c=='<') code="&lt;";
                else if(c=='>') code="&gt;";
                else if(c=='"') code="&quot;";
                else if(c=='_' && i+6<text.Length && text[i+1]=='x' && text[i+6]=='_' &&
                    ushort.TryParse(text.Substring(i+2,4),NumberStyles.HexNumber,Inv,out _)) code="_x005F_";
                else if(c=='\r' || c<' ' && c!='\n' && c!='\t') code="_x"+((int)c).ToString("X4",Inv)+"_";
                else if(c=='\uffff' || c=='\ufffe' ||
                    char.IsHighSurrogate(c) && (i+1==text.Length || !char.IsLowSurrogate(text[i+1])) ||
                    char.IsLowSurrogate(c) && (i==0 || !char.IsHighSurrogate(text[i-1]))) code="\ufffd";
                if(code!=null) (s??(s=new StringBuilder(text,0,i,text.Length+16))).Append(code);
                else s?.Append(c);
            }
            return s?.ToString()??text;
        }

        Stream Open(string path)
        {
            var entry=archive.CreateEntry(path,CompressionLevel.Fastest);
            entry.LastWriteTime=new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);
            return entry.Open();
        }
        void Part(string path,string xml)
        {
            using var w=new StreamWriter(Open(path),Utf8);
            w.Write(xml);
        }
        string Address(int n)=>"'"+Xml(names[n].Replace("'","''"))+"'!";
        static string PartName(int n)=>"worksheets/sheet"+(n+1).ToString(Inv)+".xml";
        static string Id(int n)=>"rId"+(n+1).ToString(Inv);
        static string Relation(string id,string type,string target)=>
            "<Relationship Id=\""+id+"\" Type=\""+Rel+"/"+type+"\" Target=\""+target+"\"/>";

        void PackageParts(Func<string,byte[]> asset)
        {
            void Resource(string path,string file)
            {
                var data=asset(file);
                if(data==null || data.Length==0) throw new InvalidDataException("Missing "+file);
                using var part=Open(path);
                part.Write(data,0,data.Length);
            }
            Resource("xl/styles.xml","Workbook.xml");
            Resource("xl/theme/theme1.xml","Theme.xml");
            Part("_rels/.rels","<Relationships xmlns=\""+Package+"\">"+
                Relation("rId1","officeDocument","xl/workbook.xml")+"</Relationships>");
            var types=new StringBuilder("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"+
                "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"+
                "<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            void Declare(string file,string type)=>types.Append("<Override PartName=\"/xl/"+file+"\" ContentType=\""+Content+type+"+xml\"/>");
            types.Append("<Override PartName=\"/xl/theme/theme1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.theme+xml\"/>");
            Declare("workbook.xml","sheet.main"); Declare("styles.xml","styles");
            var rels=new StringBuilder("<Relationships xmlns=\""+Package+"\">");
            var x=new StringBuilder("<workbook xmlns=\""+Main+"\" xmlns:r=\""+Rel+
                "\"><bookViews><workbookView activeTab=\"0\"/></bookViews><sheets>");
            foreach(int i in Order)
            {
                Declare(PartName(i),"worksheet");
                rels.Append(Relation(Id(i),"worksheet",PartName(i)));
                x.Append("<sheet name=\""+Xml(names[i])+"\" sheetId=\""+(i+1)+"\" r:id=\""+Id(i)+"\"/>");
            }
            x.Append("</sheets><definedNames>");
            for(int i=0;i<Order.Length;i++)
            {
                int n=Order[i];
                if(n!=0) x.Append("<definedName name=\"_xlnm.Print_Titles\" localSheetId=\""+i+"\">"+
                    Address(n)+"$1:$5</definedName>");
            }
            x.Append("</definedNames><calcPr calcMode=\"autoNoTable\" iterate=\"1\" iterateCount=\"100\" iterateDelta=\"0.001\"/></workbook>");
            rels.Append(Relation(Id(Order.Length+1),"theme","theme/theme1.xml"));
            rels.Append(Relation(Id(Order.Length),"styles","styles.xml"));
            Part("[Content_Types].xml",types.Append("</Types>").ToString());
            Part("xl/_rels/workbook.xml.rels",rels.Append("</Relationships>").ToString());
            Part("xl/workbook.xml",x.ToString());
        }
    }
}
