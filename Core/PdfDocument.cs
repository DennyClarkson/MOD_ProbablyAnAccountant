using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace ProbablyAccountant
{
    // The player does not need a PDF printer, a system CJK font or network
    // access. Only the fixed bilingual report vocabulary can enter this file.
    internal sealed class PdfDocument
    {
        static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        static string N(double n)=>n.ToString("0.###",Inv);
        static string Hex(int n)=>n.ToString("X4",Inv);
        static byte[] Ascii(string text)=>Encoding.ASCII.GetBytes(text);
        static string Title(string title)=>"<FEFF"+string.Concat(title.Select(c=>Hex(c)))+">";
        readonly Dictionary<char,(int Code,int Width)> glyphs=new Dictionary<char,(int,int)>();
        readonly List<byte[]> objects=new List<byte[]> {null,null,null}; // Catalog, pages, outlines.
        readonly List<(int Ref,string Name)> pages=new List<(int,string)>();
        readonly List<(int Ref,int Page)> links=new List<(int,int)>();
        readonly int font;
        int Reserve() { objects.Add(null); return objects.Count; }
        void Set(int id,string value)=>objects[id-1]=Ascii(value);
        int Add(string value) { int id=Reserve(); Set(id,value); return id; }
        int Stream(byte[] data,string attrs="")
        {
            var header=Ascii("<< /Length "+data.Length+" "+attrs+">>\nstream\n");
            var end=Ascii("\nendstream");
            var all=new byte[header.Length+data.Length+end.Length];
            header.CopyTo(all,0); data.CopyTo(all,header.Length); end.CopyTo(all,header.Length+data.Length);
            objects.Add(all); return objects.Count;
        }

        internal PdfDocument(byte[] resource)
        {
            var map=TrueType.Read(resource,glyphs);
            int count=map.Count;
            int program=Stream(resource,"/Length1 "+resource.Length+" ");
            const string name="/SHPFIN+ShopLedger";
            int descriptor=Add("<< /Type /FontDescriptor /FontName "+name+
                " /Flags 4 /FontBBox [-1000 -400 2000 1200] /ItalicAngle 0 /Ascent 880 /Descent -120"+
                " /CapHeight 733 /StemV 80 /FontFile2 "+program+" 0 R >>");
            var cmap=new StringBuilder("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n"+
                "/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n"+
                "/CMapName /Shop-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
            var widths=new StringBuilder();
            int k=0;
            foreach(var entry in map)
            {
                if(k%100==0) cmap.Append(Math.Min(100,count-k)+" beginbfchar\n");
                cmap.Append("<"+Hex(entry.Key)+"> <"+Hex(entry.Value)+">\n");
                if(++k%100==0 || k==count) cmap.Append("endbfchar\n");
                if(glyphs[entry.Value].Width!=1000) widths.Append(entry.Key+" ["+glyphs[entry.Value].Width+"] ");
            }
            cmap.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend");
            int unicode=Stream(Ascii(cmap.ToString()));
            int cid=Add("<< /Type /Font /Subtype /CIDFontType2 /BaseFont "+name+
                " /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >>"+
                " /CIDToGIDMap /Identity /FontDescriptor "+descriptor+" 0 R /DW 1000 /W ["+widths+"] >>");
            font=Add("<< /Type /Font /Subtype /Type0 /BaseFont "+name+
                " /Encoding /Identity-H /DescendantFonts ["+cid+" 0 R] /ToUnicode "+unicode+" 0 R >>");
        }

        const int Height=842;
        readonly StringBuilder canvas=new StringBuilder();
        readonly StringBuilder annotations=new StringBuilder();
        internal void Line(double x,double top,double right,double width,string color)=>
            Segment(x,top,right,top,width,color);
        internal void Segment(double x,double y,double endX,double endY,double width,string color)=>
            canvas.Append("q "+color+" RG "+N(width)+" w "+N(x)+" "+N(Height-y)+" m "+N(endX)+" "+N(Height-endY)+" l S Q\n");
        // A zero-length path with a round cap is a filled vector circle.
        internal void Dot(double x,double y,double diameter,string color)
        {
            string pos=N(x)+" "+N(Height-y);
            canvas.Append("q "+color+" RG "+N(diameter)+" w 1 J "+pos+" m "+pos+" l S Q\n");
        }
        internal void Box(double x,double top,double width,double height,string color)=>
            canvas.Append("q "+color+" rg "+N(x)+" "+N(Height-top-height)+" "+N(width)+" "+N(height)+" re f Q\n");
        internal double Width(string value,double size)
        {
            double units=0;
            foreach(char c in value)
            {
                if(!glyphs.TryGetValue(c,out var g)) throw new InvalidDataException("Missing report character U+"+Hex(c));
                units+=g.Width;
            }
            return units*size/1000;
        }
        internal void Text(double x,double baseline,string value,double size,string color,
            bool bold=false,bool right=false,double width=510)
        {
            double advance=Width(value,size);
            if(advance>width) { size=size*width/advance; advance=width; }
            if(right) x-=advance;
            if(x<0 || x+advance>595.1 || baseline<0 || baseline>=Height)
                throw new InvalidOperationException("Outside report page");
            canvas.Append("q "+color+" rg ");
            if(bold) canvas.Append(color+" RG "+N(size*.026)+" w ");
            canvas.Append("BT /F "+N(size)+" Tf "+(bold?"2":"0")+" Tr "+N(x)+" "+N(Height-baseline)+" Td <");
            foreach(char c in value) canvas.Append(Hex(glyphs[c].Code));
            canvas.Append("> Tj ET Q\n");
        }
        internal void Link(int page,int top,int bottom)
        {
            int n=Reserve();
            links.Add((n,page));
            annotations.Append(n+" 0 R ");
            Set(n,"<< /Type /Annot /Subtype /Link /Border [0 0 0] /Rect [42 "+(Height-bottom)+" 553 "+(Height-top)+"] ");
        }
        internal void Page(string name)
        {
            int content=Stream(Ascii(canvas.ToString()));
            int id=Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F "+font+
                " 0 R >> >> /Contents "+content+" 0 R /Annots ["+annotations+"] >>");
            pages.Add((id,name));
            canvas.Clear(); annotations.Clear();
        }
        internal byte[] Finish(string title)
        {
            if(canvas.Length!=0 || pages.Count==0) throw new InvalidOperationException("Incomplete PDF page");
            Set(1,"<< /Type /Catalog /Pages 2 0 R /Outlines 3 0 R /Lang (zh-CN) >>");
            Set(2,"<< /Type /Pages /Kids ["+string.Join(" ",pages.Select(p=>p.Ref+" 0 R"))+"] /Count "+pages.Count+" >>");
            string Dest(int page)=>"/Dest ["+pages[page-1].Ref+" 0 R /Fit] >>";
            foreach(var link in links) Set(link.Ref,Encoding.ASCII.GetString(objects[link.Ref-1])+Dest(link.Page));
            int first=objects.Count+1,last=first+pages.Count-1;
            Set(3,"<< /Type /Outlines /First "+first+" 0 R /Last "+last+" 0 R /Count "+pages.Count+" >>");
            for(int i=0;i<pages.Count;i++)
                Add("<< /Title "+Title(pages[i].Name)+" /Parent 3 0 R "+
                    (i==0?"":"/Prev "+(first+i-1)+" 0 R ")+(i==pages.Count-1?"":"/Next "+(first+i+1)+" 0 R ")+Dest(i+1));
            int info=Add("<< /Title "+Title(title)+" /Creator (Probably an Accountant) >>");
            using var buffer=new MemoryStream();
            void Bytes(byte[] bytes)=>buffer.Write(bytes,0,bytes.Length);
            void Write(string value)=>Bytes(Ascii(value));
            Write("%PDF-1.7\n%"); Bytes(new byte[]{226,227,207,211,10});
            var xref=new StringBuilder("xref\n0 "+(objects.Count+1)+"\n0000000000 65535 f \n");
            for(int i=0;i<objects.Count;i++)
            {
                xref.Append(buffer.Position.ToString("D10",Inv)+" 00000 n \n");
                Write((i+1)+" 0 obj\n"); Bytes(objects[i]); Write("\nendobj\n");
            }
            long start=buffer.Position;
            Write(xref+"trailer\n<< /Size "+(objects.Count+1)+" /Root 1 0 R /Info "+info+" 0 R >>\nstartxref\n"+start+"\n%%EOF\n");
            return buffer.ToArray();
        }
    }
}
