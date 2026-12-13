using System;
using System.Collections.Generic;
using TMPro;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static void Through(string key,int index)
        {
            Navigate("journal",x=>{
                x.From=Book.First;x.To=Book.Journal[index].Day;x.Span=x.To-x.From+1;
                x.Until=index+1; x.Filter=key; x.Exact=true; x.SealedOnly=x.To<Book.Day;
            });
        }

        // The highlighted total is either this stage's addition or the share
        // released to products. Do not display the sum of both as a new cost.
        static void Production(int index,ProductionCard card)
        {
            Row();
            Shade(true);
            string amount=card.Priced?N(card.Total):"—";
            string heading=T(card.Phase=="batchBase"?"batchBase":card.Missing?"batchKnown":
                card.Output?"batchTotal":card.Phase=="batchPower"?"batchPower":"batchCharge");
            TLabel(heading,246,44,accent:true);
            ui.Last.text.fontSizeMax=21;
            ui.Last.text.fontStyle=FontStyles.Bold;
            TLabel(amount,188,44,true,true);
            ui.Last.text.fontSizeMax=24;
            ui.Last.text.name="CSA.Figure";
            Button(T("productionTrace"),()=>Find(card.Job),240,height:38);
            Button(T(v.AllLines?"batchReturn":"batchPostings"),()=>{
                v.AllLines=!v.AllLines;Refresh();
            },214,v.AllLines,height:38);
            End();
            if(v.AllLines) return;
            var prior=card.Inputs(Book,index);
            var lines=new List<(int Index,ProductionCard Card,ProductionCard.Piece Piece)>();
            void Add(int n,ProductionCard c)
            {
                foreach(var p in c.Parts) lines.Add((n,c,p));
            }
            if(prior!=null) foreach(var stage in prior) Add(stage.Index,stage.Card);
            Add(index,card);
            if(card.Discarded) Compact(T("batchLost"),TWidth);
            else if(prior!=null) Compact(T("batchOnce"),TWidth);
            else if(card.Output) Compact(T(card.Phase=="batchBase"?"batchEstimated":"batchNoFeed"),TWidth);
            if(lines.Count>9) PageBar(lines.Count,9);
            TableStrip();
            ColumnLabel("batchPhase",150);
            ColumnLabel("lot",367);
            ColumnLabel("voucher",113);
            ColumnLabel("batchUnits",112,true);
            ColumnLabel("batchCost",140,true);
            End();
            int offset=lines.Count>9?v.Offset*9:0;
            for(int k=offset;k<Math.Min(offset+9,lines.Count);k++)
            {
                var row=lines[k];
                var stage=row.Card;
                var piece=row.Piece;
                int n=row.Index;
                string key=string.IsNullOrEmpty(piece.Key)?stage.Job:piece.Key;
                string name=piece.Label!=null?T(piece.Label):ItemNames.At(Book,key,n);
                string kind=T(stage.Phase), units=piece.Units??"";
                string figure=piece.Amount.HasValue?N(piece.Amount.Value):"—";
                bool other=n!=index;
                void Open()
                {
                    if(other) Navigate("voucher",x=>x.Selected=n);
                    else Through(key,n);
                }
                string hint=VoucherId(n)+"  "+T("day",Book.Journal[n].Day)+"  "+kind+"   "+figure+
                    "\n"+name+" "+units+"\n"+key+"\n"+T(other?"tHow":"batchViewSource");
                var line=OpenRow(TWidth,43,Open,hint.Replace("<","(").Replace(">",")"),(k&1)!=0,stage.Output);
                line.Cell(kind,150,ink:stage.Output?Paper.Sea:Paper.Ink,bold:true);
                line.Cell(ItemNames.Brief(name,34)+"  ›",367,ink:Paper.Sea,bold:stage.Output,wrap:true);
                line.Cell(VoucherId(n),113);
                line.Cell(ItemNames.Brief(units,14),112,true,Paper.Ink);
                line.Cell(figure,140,true,gap:0,bold:true);
                line.Show();
            }
            if(!card.Output) Compact(T("batchSourceTip"),TWidth);
            if(!card.Output) RelatedVouchers(index);
        }
    }
}
