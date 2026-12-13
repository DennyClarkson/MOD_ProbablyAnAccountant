using System;
using System.Collections.Generic;
using System.Linq;
using static ProbablyAccountant.ItemNames;

namespace ProbablyAccountant
{
    static class LotIndexTests
    {
        static int checks;
        static void Check(bool ok,string reason)
        {
            if(!ok) throw new Exception(reason);
            checks++;
        }

        static void Ordering()
        {
            Check(LotIndex.Units(.001m)=="0.001" && LotIndex.Units(.0000000000000000000000000001m)!="0",
                "Positive stock must not disappear below the monetary rounding unit");
            Check(LotIndex.Units(1111.2000m)=="1,111.2" && LotIndex.Units(1m)=="1",
                "Quantities retain precision independently of prices");
            string[] keys={
                "grow/2/10","grow/10/2","item/0/a","item/00/a","item/2/a","item/002/a",
                "item/40/a","item/399/a","item/400/a","item/123456789012345678901234567890/a",
                "pool/mixed","power/item/40/a","power/item/399/a",Book.CommissaryKey,
                "print/item/3/z","print/item/42/z","recycle/progress/item/4/x","unknown#4","unknown#12"
            };
            var source=Enumerable.Reverse(keys).ToDictionary(k=>k,k=>new Lot{Qty=1,Cost=1});
            var original=source.Keys.ToArray();
            string NoName(string k)=>throw new Exception("Unexpected name lookup on "+k);
            string[] Order(LotOrder order)=>LotIndex.Sort(source,order,NoName).Select(p=>p.Key).ToArray();
            Check(Order(LotOrder.Id).SequenceEqual(keys),"Natural order across key formats");
            Check(Order(LotOrder.Quantity).SequenceEqual(keys),"Natural tie-break for quantity");
            Check(Order(LotOrder.Net).SequenceEqual(keys),"Natural tie-break for net");
            Check(Order((LotOrder)42).SequenceEqual(keys),"Unknown order falls back to ID");
            Check(source.Keys.SequenceEqual(original),"Sort mutated book.Lots");
            source.Clear();
            Check(Order(LotOrder.Id).Length==0,"Empty list");
            source["item/40/z"]=new Lot{Qty=1.75m,Cost=17,Reserve=16};
            source["item/10/a"]=new Lot{Qty=2,Cost=5};
            source["item/2/a"]=new Lot{Qty=2,Cost=2,Missing=true};
            source["item/1/m"]=new Lot{Qty=.5m,Missing=true};
            source["item/9/g"]=new Lot{Qty=3};
            Check(Order(LotOrder.Net).SequenceEqual(new[]{"item/10/a","item/2/a","item/40/z","item/9/g","item/1/m"}),
                "Use carrying amount, including partial costs, and put unknown after known zero");
            Check(Order(LotOrder.Quantity).SequenceEqual(new[]{"item/9/g","item/2/a","item/10/a","item/40/z","item/1/m"}),
                "Sort decimal quantity descending");
            int reads=0;
            var names=LotIndex.Sort(source.Where(p=>!p.Value.Missing),LotOrder.Name,k=>{
                reads++;
                return k.EndsWith("/g",StringComparison.Ordinal)?"Zoo":k.EndsWith("/z",StringComparison.Ordinal)?"apple":"Berry";
            });
            Check(names.Select(p=>p.Key).SequenceEqual(new[]{"item/40/z","item/10/a","item/9/g"}) && reads==3,
                "Name sort uses one translated label per match");
            source.Clear();
            const int count=1203;
            for(int i=count;i>0;i--) source.Add("item/"+i+"/same",new Lot{Qty=1});
            names=LotIndex.Sort(source,LotOrder.Name,k=>Lot(k));
            Check(names.Count==count && names.Skip(390).Take(10).Select(p=>p.Key)
                .SequenceEqual(Enumerable.Range(391,10).Select(i=>"item/"+i+"/same")),"Sort before paging");
            Check(names.Skip(1200).Count()==3 && names.Last().Key=="item/1203/same","Last partial page");
        }

        static void Quantities()
        {
            const string key="item/40/a",other="item/400/a";
            string Read(string raw,string target=key)
            {
                string full=Details(raw,null,-1,target,out string quantity);
                Check(full==Details(raw),"Lost original tooltip detail");
                return quantity;
            }
            Check(Read(key+" ×1 · "+other+" ×9")==" ×1","Prefix collision");
            Check(Read(key+" ×1 · "+other+" ×9",other)==" ×9","Non-leading item");
            Check(Read("job ← "+key+" ×0.2500 · "+other+" ×3")==" ×0.2500","Retain exact decimal");
            Check(Read(key+" ×3/8 → job")==" ×3/8","Used/available is a ratio");
            Check(Read(key+" → "+key+" ×1")==" ×1","Finish uses same job and product key");
            Check(Read(key+" ×1 → "+Book.CommissaryKey+" ×40",Book.CommissaryKey)==" ×40","Point quantity");
            Check(Read("pool/odd ×key ×2","pool/odd ×key")==" ×2","Match literal multiplication in key");
            Check(Read("pool/odd ×key ×2","pool/odd")=="","Ambiguous shorter key");
            foreach(string raw in new[]{null,"",key,other+" ×1",other+" ×1 → "+key,key+" ×3 · "+key+" ×2",
                key+" ×-1",key+" ×0",key+" ×2/0",key+" ×5/3",key+" ×9,999",key+" ×1.2/3",key+" ×old"})
                Check(Read(raw)=="","Invented quantity on "+raw);
            var b=new Book("lot-list",1);
            b.Post("cash",A.Cash,A.Capital,42,Flow.Financing,key);
            b.Gift("gift",new Part(key,"a",7));
            b.Use("consume",new Part(key,"a",2),A.Expense);
            Check(Read(b.Journal[0].Item)=="" && Read(b.Journal[1].Item)==" ×7" && Read(b.Journal[2].Item)==" ×2"
                && b.Lots[key].Qty==5,"Cash, current quantity and each historical quantity must stay distinct");
            var wine=new Part("item/398/wine_bottle","wine_bottle");
            var berry=new Part("item/401/wine_berry","wine_berry");
            b.Gift("empty",wine);
            b.Gift("berry",berry);
            b.BottleInputs(b.Id("wine.start"),wine,new[]{berry},true);
            int done=b.Journal.Count;
            b.Finish(b.Id("wine.finish"),wine.Key,wine);
            foreach(string lang in new[]{"简体中文","English"})
            {
                L.Language=lang;
                Prepare();
                string receipt=Details(b.Journal[done].Item,b,done,wine.Key,out string units);
                string product=At(b,wine.Key,done);
                Check(receipt==At(b,wine.Key,done-1)+" -> "+product+" ×1" &&
                    IndexLabel(product,units,24)==product+" ×1","Retain both stages in the tooltip and only the output unit in the row");
                string name=At(b,key);
                Check(IndexLabel(name," ×1",24)==name+" ×1","Uncropped trace");
                string longName=string.Concat(Enumerable.Repeat("临时 Very long · 😀",20))+"  #2147483647";
                string cell=IndexLabel(longName," ×1",24);
                Check(cell.EndsWith("#2147483647 ×1",StringComparison.Ordinal),"Keep full ID and unit");
                var utf8=new System.Text.UTF8Encoding(false,true);
                foreach(var label in new[]{longName,new string('名',70),string.Concat(Enumerable.Repeat("😀",50))})
                foreach(var unit in new[]{""," ×1"," ×2/17"," ×3.45678901234567890123456789"})
                foreach(int width in new[]{24,28,36})
                {
                    string clipped=IndexLabel(label,unit,width);
                    utf8.GetByteCount(clipped);
                    Check(clipped.Sum(c=>c>255?2:1)<=width && (clipped.EndsWith(unit,StringComparison.Ordinal)
                        || clipped.EndsWith(" ×…",StringComparison.Ordinal)),"Clip without splitting a unit");
                }
            }
        }

        internal static void Run()
        {
            Check(LotIndex.UnitValue(new Lot{Cost=10,Reserve=2,Qty=3})=="2.6667" &&
                LotIndex.UnitValue(new Lot{Cost=0.01m,Qty=1000})=="<0.0001" &&
                LotIndex.UnitValue(new Lot{Cost=1,Qty=.005m})=="200" &&
                LotIndex.UnitValue(new Lot{Cost=13,Reserve=13,Qty=1})=="0" &&
                LotIndex.UnitValue(new Lot{Cost=4,Qty=10,Missing=true})==null &&
                LotIndex.UnitValue(new Lot{Cost=decimal.MaxValue,Qty=.1m})==null,
                "Unit value uses net cost and preserves missing and sub-cent data");
            Ordering();
            Quantities();
            Console.WriteLine("PASS: {0} offline lot order and exact trace checks.",checks);
        }
    }
}
