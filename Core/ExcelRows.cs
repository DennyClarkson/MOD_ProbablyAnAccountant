using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace ProbablyAccountant
{
    internal sealed partial class ExcelBook
    {
        // Style numbers match Reports/Workbook.xml. The source passes decimal
        // quantities and amounts separately from integers, IDs and nulls.
        enum Style { Normal,Title,Back,Head,Text,Money,Count,Total,Group,BoldAmount,Note,Check,Quantity,
            Key,Rate,Link,MoneyTint,TextTint,CountTint,Emphasis }

        // Keep one row of value types, without boxing every day, unit and
        // debit. A long shop can have hundreds of thousands of numeric cells.
        struct Cell
        {
            internal string Text;
            internal int? Count;
            internal decimal? Amount;
        }
        sealed class RowBuffer : LedgerCsv.Sheet
        {
            readonly Cell[] cells;
            readonly Action<Cell[]> flush;
            int used;
            internal RowBuffer(int count,Action<Cell[]> write) { cells=new Cell[count]; flush=write; }
            internal override void Empty(int count=1) { Array.Clear(cells,used,count); used+=count; }
            internal override void Text(string text)=>cells[used++]=new Cell{Text=text};
            internal override void Integer(int number)=>cells[used++]=new Cell{Count=number};
            internal override void Amount(decimal? amount)=>cells[used++]=new Cell{Amount=amount};
            internal override void End()
            {
                if(used!=cells.Length) throw new InvalidDataException("Worksheet column count");
                flush(cells); used=0;
            }
        }

        static int Length(string s)
        {
            int width=0;
            foreach(char c in s) width+=c=='\t'?4:c>255?2:1;
            return width;
        }
        static int Width(string header,int n,int i)
        {
            if(n==0) return new[]{32,30,36,20,20,20,26,20,20,31}[i];
            if(i==0 && n==5) return 36;
            if(n==5 && i==1) return 43;
            if(n==18 && i==12) return 68;
            if(n==18 && i==13) return 30;
            if(n==5 && i>=5) return 28;
            if(n==20 && i==2) return 96;
            if(n==20 && i==1) return 31;
            if(n==21 && i>=6) return i==8?22:42;
            if(n==7 && (i==5 || i==11)) return 50;
            if(n==7 && (i==4 || i==10) || n==9 && (i==1 || i==4)) return 40;
            if(n==1 && (i==6 || i==7 || i==16 || i==18) ||
               n==2 && (i==8 || i==10) || n==3 && (i==0 || i==4 || i==7) ||
               n==18 && (i==4 || i>=8) || n==22 && (i==3 || i==4 || i==6 || i==7) ||
               n==15 && (i==1 || i==2) || n==14 && i==3 || n==16 && (i==3 || i==4)) return 44;
            if(n==1 && (i==8 || i==9) || n==2 && (i==4 || i==6) || n==4 && i==4) return 33;
            return Math.Max(19,Math.Min(39,Length(header)+7));
        }

        string Caption(int n)
        {
            if(n==15 || n==20) return Format("xlDay",day);
            if(n==4 || n==5 || n==6 || n==7 || n==8 || n==9 || n==10 || n==11 || n==12 || n==17)
                return cutoff>0?Format("xlCutoff",cutoff):T("xlNone");
            return "";
        }
        static bool Rate(int n,int c)=>n==1 && c==22 || n==12 && (c==19 || c==20 || c==23) ||
            n==10 && (c==2 || c==3 || c==4 || c==7) || n==19 && c==5;
        static bool Units(int n,int c)=>n==1 && c==17 || n==15 && (c==5 || c==9) ||
            n==22 && c==8 || n==12 && c==13;
        static bool Check(int n,int c)=>n==17 && c>=14 && c<=17;
        // Repeatable XML fragments and common prices. Bound all caches,
        // including on books where every amount is different.
        static readonly string[] TextStyle=Styles(" t=\"inlineStr\"><is><t xml:space=\"preserve\">");
        static readonly string[] NumberStyle=Styles("><v>");
        static string[] Styles(string ending)=>Enumerable.Range(0,(int)Style.Emphasis+1)
            .Select(i=>"\" s=\""+i.ToString(Inv)+"\""+ending).ToArray();
        readonly Dictionary<decimal,string> amounts=new Dictionary<decimal,string>();
        string Numeric(decimal amount)
        {
            if(amounts.TryGetValue(amount,out string value)) return value;
            value=amount.ToString("0.############################",Inv);
            if(amounts.Count<512) amounts.Add(amount,value);
            return value;
        }

        void WriteSheet(ReportExport.TableData table)
        {
            int n=table.Number;
            bool index=n==0;
            var headers=(string[])table.Headers.Clone();
            if(index) headers[0]=T("xlLink");
            int count=headers.Length, head=index?7:5, row=head;
            var widths=headers.Select((h,i)=>Width(h,n,i)).ToArray();
            var cols=Enumerable.Range(2,count).Select(Column).ToArray();
            var links=new List<string>();
            var totals=new HashSet<string>();
            if(n==5)
                foreach(var line in StatementLayout.Sheets.SelectMany(x=>x))
                    if(line.Total) totals.Add(T(line.Key));
            string total=T("total"), net=T("net"), received=T("shopReceived"), paid=T("shopPaid"), cash=T("cashEnd");
            using var w=new StreamWriter(Open("xl/"+PartName(n)),Utf8,32768);
            void Link(string cell,int target)=>links.Add("<hyperlink ref=\""+cell+"\" location=\""+Address(target)+"B2\"/>");
            void Begin(int r,int height=14)=>w.Write("<row r=\""+r+"\" ht=\""+height+"\" customHeight=\"1\">");
            void End()=>w.Write("</row>");
            void Text(string c,string value,Style style)
            {
                w.Write("<c r=\""+c+"\" s=\""+(int)style+"\" t=\"inlineStr\"><is><t xml:space=\"preserve\">");
                w.Write(Xml(value)); w.Write("</t></is></c>");
            }
            void Number(string c,string value,Style style,string formula=null)
            {
                w.Write("<c r=\""+c+"\" s=\""+(int)style+"\">");
                if(formula!=null) w.Write("<f>"+formula+"</f>");
                w.Write("<v>"+value+"</v></c>");
            }

            string color=index || n==21 || n==5 || n==6?"FF233B50":n==1 || n==2 || n==3?"FF336B87":"FF91A7B5";
            w.Write("<worksheet xmlns=\""+Main+"\"><sheetPr><tabColor rgb=\""+color+"\"/>"+
                "<pageSetUpPr fitToPage=\"1\"/></sheetPr><sheetViews><sheetView showGridLines=\"0\" workbookViewId=\"0\">");
            if(!index)
            {
                int freeze=n==5 || n==1 || n==2 || n==16 || n==18 || n==22?4:2;
                string corner=Column(freeze+1)+(head+1);
                w.Write("<pane xSplit=\""+freeze+"\" ySplit=\""+head+"\" topLeftCell=\""+corner+
                    "\" activePane=\"bottomRight\" state=\"frozen\"/><selection pane=\"bottomRight\" activeCell=\""+
                    corner+"\" sqref=\""+corner+"\"/>");
            }
            w.Write("</sheetView></sheetViews><sheetFormatPr defaultRowHeight=\"15\"/>"+
                "<cols><col min=\"1\" max=\"1\" width=\"2.83203125\" customWidth=\"1\"/>");
            for(int i=0;i<count;i++) w.Write("<col min=\""+(i+2)+"\" max=\""+(i+2)+"\" width=\""+widths[i]+"\" customWidth=\"1\"/>");
            w.Write("</cols><sheetData>");
            Begin(2,24);
            string caption=Caption(n);
            Text("B2",Format("xlHeading",T("xl"+n),from,to)+(caption.Length>0?"    "+caption:""),Style.Title);
            for(int i=1;i<count;i++) w.Write("<c r=\""+cols[i]+"2\" s=\"1\"/>");
            End();
            Begin(3,16);
            Text("B3",names[n],Style.Note);
            if(index) Text("D3",T("xlCredits"),Style.Note);
            else { Text("D3",T("xlBack"),Style.Back); Link("D3",0); }
            End();
            if(index)
            {
                Begin(5,18);
                var labels=new[]{received,paid,cash,net};
                for(int i=0;i<labels.Length;i++)
                {
                    string key=labels[i];
                    Text(cols[2*i]+"5",i==2?T("xlBalance"):i==3?T("shopProfit"):key,Style.Group);
                    if(headlines.TryGetValue(key,out var item))
                        Number(cols[2*i+1]+"5",Numeric(item.Amount),Style.Total,Address(21)+"J"+item.Row);
                }
                End();
            }
            Begin(head,30);
            for(int i=0;i<count;i++) Text(cols[i]+head,headers[i],Style.Head);
            End();
            var starts=cols.Select(c=>"<c r=\""+c).ToArray();
            void Output(Cell[] cells)
            {
                if(++row>1048576) throw new LimitException();
                if(index)
                {
                    int id=int.Parse(cells[0].Text.Substring(0,2),Inv);
                    cells[0].Text=names[id]; Link("B"+row,id);
                }
                string label=n==21?cells[7].Text:n==5 || n==3?cells[1].Text:n==4?cells[4].Text:null;
                bool strong=n==5 && totals.Contains(label) || (n==3 || n==4) && label==total ||
                    n==21 && (label==cash || label==net);
                if(n==21 && (label==net || label==received || label==paid || label==cash) &&
                    cells[8].Amount is decimal value) headlines[label]=(row,value);
                int lines=1;
                for(int i=0;i<count;i++) if(cells[i].Text is string text)
                {
                    int width=widths[i]-5, size=Length(text);
                    if(text.IndexOf('\n')>=0)
                        lines=Math.Max(lines,text.Split('\n').Sum(line=>Math.Max(1,(Length(line)+width-1)/width)));
                    else if(size>width) lines=Math.Max(lines,(size+width-1)/width);
                }
                string rowText=row.ToString(Inv);
                w.Write("<row r=\""); w.Write(rowText);
                if(lines==1) w.Write("\" ht=\"16\" customHeight=\"1\">");
                else
                {
                    w.Write("\" ht=\""); w.Write(Math.Min(409,lines*16+3).ToString(Inv));
                    w.Write("\" customHeight=\"1\">");
                }
                bool tint=row%2==1;
                for(int i=0;i<count;i++)
                {
                    var v=cells[i];
                    if(v.Text==null && !v.Count.HasValue && !v.Amount.HasValue) continue;
                    w.Write(starts[i]); w.Write(rowText);
                    if(v.Text!=null)
                    {
                        var style=index && i==0?Style.Link:strong?Style.Group:tint?Style.TextTint:Style.Text;
                        w.Write(TextStyle[(int)style]); w.Write(Xml(v.Text)); w.Write("</t></is></c>");
                    }
                    else if(v.Count.HasValue)
                    {
                        w.Write(NumberStyle[(int)(tint?Style.CountTint:Style.Count)]);
                        w.Write(v.Count.Value.ToString(Inv)); w.Write("</v></c>");
                    }
                    else
                    {
                        decimal amount=v.Amount.Value;
                        bool rate=Rate(n,i);
                        var style=rate?Style.Rate:Check(n,i)?Style.Check:
                            Units(n,i) && decimal.Truncate(amount)!=amount?Style.Quantity:strong?Style.Total:tint?Style.MoneyTint:Style.Money;
                        w.Write(NumberStyle[(int)style]); w.Write(Numeric(rate?amount/100:amount)); w.Write("</v></c>");
                    }
                }
                End();
            }
            table.Rows(new RowBuffer(count,Output));
            w.Write("</sheetData>");
            if(!index && row>head) w.Write("<autoFilter ref=\"B"+head+":"+cols[count-1]+row+"\"/>");
            w.Write("<hyperlinks>"+string.Join("",links)+"</hyperlinks>"+
                "<pageMargins left=\"0.25\" right=\"0.25\" top=\"0.25\" bottom=\"0.25\" header=\"0.1\" footer=\"0.1\"/>"+
                "<pageSetup paperSize=\"9\" orientation=\"landscape\" fitToWidth=\"1\" fitToHeight=\"0\"/></worksheet>");
        }
    }
}
