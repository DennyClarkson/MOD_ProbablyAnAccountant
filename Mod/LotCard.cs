using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        // The same transfer appears on both stock cards. Make its direction
        // explicit, without negating an amount in the historical journal.
        static string LotStep(Entry e,string key)
        {
            if(e.Kind==Kind.Move && !e.Missing && e.Id.StartsWith("liquid.move/",StringComparison.Ordinal))
            {
                if(e.Item.StartsWith(key+" → ",StringComparison.Ordinal)) return T("lotPourOut");
                if(e.Item.EndsWith(" → "+key,StringComparison.Ordinal)) return T("lotPourIn");
            }
            return Summary(e);
        }

        static void OpenLot(string key) => Navigate("lotCard",x=>{
            x.Filter=key;x.From=x.To=Book.Day;x.Span=1;
        });

        // A live stock card. Never use a current balance to label a historical
        // voucher. A bookmark for a depleted lot still leads to its journal.
        static void LotCard()
        {
            string key=v.Filter;
            string name=ItemNames.At(Book,key);
            bool live=Book.Lots.TryGetValue(key,out var lot);
            Row();
            Compact(ItemNames.IndexLabel(name,"",55),626,true);
            ui.Last.text.fontSizeMax=ui.Last.text.fontSize=25;
            ui.Last.text.fontStyle=FontStyles.Bold;
            ui.WithTooltip((name+"\n"+key).Replace("<","(").Replace(">",")"));
            Button(T("lotJournal"),()=>Find(key),260,true);
            End();
            if(!live) { Text(T("lotSpent"),892);return; }

            string quality=lot.Missing?T(lot.HasEstimatedCost?"estBoth":"missingShort"):lot.HasEstimatedCost?
                T("estShort"):lot.Cost==0?T("freeShort"):T("lotRecorded");
            Row();
            var band=ui.CurrentContainer.gameObject.AddComponent<Image>();
            band.raycastTarget=false;band.color=lot.Missing?Paper.Rust:Paper.Sea;
            void Caption(string title,int width)
            {
                Compact("  "+title,width);
                ui.Last.SetPreferredSize(width,36);
                ui.Last.text.name="CSA.Band";
            }
            Caption(T("day",Book.Day)+"  /  "+T("a"+lot.Account),422);
            Caption(T("qty")+"  "+LotIndex.Units(lot.Qty),254);
            Caption(quality,200);
            End();
            Row();
            Compact(T("lotBasis"),318,true);
            foreach(string title in new[]{"cost","reserve","carrying"}) RightLabel(T(title),183,true);
            End();
            Rule(890,1);

            void Component(string title,decimal cost,decimal reserve,bool total=false)
            {
                Row();
                if(total) Shade(true);
                Compact("  "+T(title),318,total);
                foreach(decimal value in new[]{cost,reserve,cost-reserve})
                    Figure(lot.Missing && lot.Cost==0?"—":N(value),183,total);
                End();
            }
            if(lot.Shell.HasValue)
            {
                var shell=lot.Shell.Value;
                Component("lotShell",shell.Cost,shell.Reserve);
                Component("lotInside",lot.Cost-shell.Cost,lot.Reserve-shell.Reserve);
            }
            Component(lot.Missing?"knownOnly":"lotTotal",lot.Cost,lot.Reserve,true);
            if(lot.Shell.HasValue && lot.Net>0 && !lot.Missing)
                StockBar(lot.Shell.Value.Net/lot.Net,"lotSplit");
            else if(lot.Reserve>0 && !lot.Missing)
                StockBar(lot.Net/lot.Cost,"lotReduction");

            Row();
            string each=LotIndex.UnitValue(lot);
            Compact(each==null?T("lotIncomplete"):T("lotEach",each),570);
            Button(T("lotAccount"),()=>Navigate("tDaily",x=>{
                x.From=x.To=Book.Day;x.Span=1;x.SingleAccount=true;x.Account=Array.IndexOf(Accounts,lot.Account);
            }),315);
            End();
            if(key==ProbablyAccountant.Book.CommissaryKey) Text(T("stampValue"),889);
            if(lot.Account==A.Equipment) Text(T(lot.Reserve>0?"lotLegacyAsset":"lotAsset"),889);
            Rule(890,2);
            Row();
            Compact(T("lotRecent"),676,true);
            RightLabel(T("traceUnit"),192,true);
            End();
            bool shade=false;
            foreach(int i in Book.PreviousMentions(key,Book.Journal.Count).Take(5))
            {
                var e=Book.Journal[i];
                void Open()=>Navigate("voucher",x=>x.Selected=i);
                Row();
                if(shade) Shade(false);
                shade=!shade;
                Button(VoucherId(i),Open,115);
                Compact(T("day",e.Day),104);
                Link(LotStep(e,key),Open,315);
                ui.WithTooltip((ItemNames.Details(e.Item,Book,i)+"\n"+e.Id).Replace("<","(").Replace(">",")"));
                Compact(e.Missing?T(e.Estimated?"estBoth":"missingShort"):e.Estimated?T("estShort"):"",118,e.Missing);
                var cost=Book.TraceCost(i,key);
                if(cost.HasValue) Amount(cost.Value,Open,192);
                else Figure("—",192);
                End();
            }
            Text(T("lotRecentHint"),888);
        }

        // The two amounts are printed as well as drawn. This stripe has no
        // input handler and uses only the reader's own RectTransforms.
        static void StockBar(decimal share,string key)
        {
            Row();
            Rule(888,10);
            var holder=ui.CurrentContainer.GetChild(0);
            holder.GetComponent<Image>().color=Paper.Mark;
            var fill=new GameObject("CSA.Share",typeof(RectTransform),typeof(Image));
            fill.transform.SetParent(holder,false);
            var rect=(RectTransform)fill.transform;
            rect.anchorMin=Vector2.zero;rect.anchorMax=new Vector2((float)share,1);
            rect.offsetMin=rect.offsetMax=Vector2.zero;
            var ink=fill.GetComponent<Image>();
            ink.raycastTarget=false;ink.color=Paper.Sea;
            End();
            decimal first=decimal.Round(share*100m,2,MidpointRounding.AwayFromZero);
            Compact(T(key,N(first),N(100-first)),888);
        }
    }
}
