using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace ProbablyAccountant
{
    internal static partial class OtherProduction
    {
        // TryPackSpill can grow a pack on a hopper's other end or in the
        // store. CarryOut uses the same function for a detachable material,
        // then destroys the loose unit. Match the one observed increment
        // before treating that destruction as a successful delivery.
        [HarmonyPatch(typeof(MaterialCompactorHelper), "TryPackUnitInto")]
        static class PackReceipt
        {
            static void Prefix(GameGridInventory __0, out Dictionary<GameItem,(decimal Qty,decimal Value)> __state)
            {
                __state=null;
                var s=active;
                if(s?.Salvage==null || s.Settled || __0==null ||
                    __0==s.Output && s.Salvage.Pending==null) return;
                __state=Economy.Capture("deconstruct.pack",()=>__0.childItems
                    .Where(i=>i.IsTag(MaterialCompactorHelper.COMPACTED_TAG))
                    .ToDictionary(i=>i,i=>(Economy.Quantity(i),(decimal)i.unitValue)));
            }

            static void Postfix(GameGridInventory __0,long __2,bool __result,
                Dictionary<GameItem,(decimal Qty,decimal Value)> __state)
            {
                var s=active;
                if(__state==null || !__result || s?.Salvage==null || s.Settled) return;
                Economy.Observe("deconstruct.pack",b=>
                {
                    GameItem found=null;
                    foreach(var item in __0.childItems)
                    {
                        if(!item.IsTag(MaterialCompactorHelper.COMPACTED_TAG)) continue;
                        __state.TryGetValue(item,out var old);
                        if(old.Qty==Economy.Quantity(item) && old.Value==item.unitValue) continue;
                        if(found!=null || Economy.Quantity(item)!=old.Qty+1 || item.unitValue!=old.Value+__2 ||
                            item.parentInventory!=__0) { s.Uncertain=true; return; }
                        found=item;
                        s.Salvage.Packed(s,item,old.Qty,old.Value,__2);
                    }
                    if(found==null) s.Uncertain=true;
                });
            }
        }

        // One night can finish several bodies and stop part way through the
        // next. The engine uses one power draw and one output grid. Keep a
        // single cost pool for that invocation, including any body still in use.
        sealed class NightSalvage
        {
            internal readonly HashSet<GameItem> Stripped=new HashSet<GameItem>();
            internal readonly Dictionary<GameItem,Part[]> Carried=new Dictionary<GameItem,Part[]>();
            readonly HashSet<GameItem> delivered=new HashSet<GameItem>();
            internal readonly HashSet<GameItem> Repacked=new HashSet<GameItem>();
            readonly List<(Part From,Part To,GameItem Pack)> transfers=new List<(Part,Part,GameItem)>();
            internal GameItem Pending { get; private set; }
            readonly Dictionary<GameItem,int> sections=new Dictionary<GameItem,int>();
            readonly Dictionary<GameItem,decimal> packs=new Dictionary<GameItem,decimal>();
            readonly HashSet<GameItem> known;

            static int Sections(GameItem body)=>
                (body.IsTag("RUINED_MACHINE_POPULATED_TAG")?1:0) |
                (body.IsTag("RUINED_MACHINE_REVEALED_TAG")?2:0) |
                (body.IsTag("RUINED_CACHE_REVEALED_TAG")?4:0);

            internal NightSalvage(GameInventory input,GameInventory output)
            {
                foreach(var body in input.childItems)
                    if(body.IsTag("RUINED_MACHINE_V2_TAG")) sections[body]=Sections(body);
                // Skip the store walk entirely when a mod uses the grid for
                // something other than the base game's ruined machines.
                if(sections.Count!=0) known=new HashSet<GameItem>(Economy.Stock());
                foreach(var item in output.childItems)
                    if(item.IsTag(MaterialCompactorHelper.COMPACTED_TAG)) packs[item]=item.unitValue;
            }

            internal void Packed(Batch s,GameItem pack,decimal before,decimal value,long unit)
            {
                string id=MaterialCompactorHelper.KindOfCompacted(pack)?.materialId;
                if(id==null || unit<0) { s.Uncertain=true; return; }
                if(pack.parentInventory!=s.Output && !s.Overflow.ContainsKey(pack) && before>0)
                    packs[pack]=value;
                Receive(s,pack,before);
                if(Pending==null) return;
                if(Pending.identifier!=id || Pending.unitValue!=unit || Economy.Quantity(Pending)!=1 ||
                    !Repacked.Add(Pending)) { s.Uncertain=true; return; }
                Expect(s,id);
                if(!s.Before.TryGetValue(Pending,out var original)) return;
                // A known unit keeps its own cost when changing packaging.
                // Only newly revealed units share in this night's allocation.
                if(original.Length!=1 || original[0].Qty!=1 || !Same(Pending,original))
                { s.Uncertain=true; return; }
                var part=Economy.Describe(pack);
                transfers.Add((original[0],new Part(part.Key,part.Type,1,unit,part.Account,unit),pack));
            }

            internal void Transfer(Book book)
            {
                foreach(var move in transfers)
                    book.Move(book.Id("material.transfer"),move.From,move.To);
            }

            internal Part Material(GameItem item,Part part,decimal before,decimal made)
            {
                if(item.parentInventory==null || before==0 && known?.Contains(item)==true ||
                    item.FindAllChildItems().Count!=0 ||
                    part.Account!=A.Raw && part.Account!=A.Goods) return null;
                if(!item.IsTag(MaterialCompactorHelper.COMPACTED_TAG))
                {
                    part.Qty=made;
                    return part;
                }
                if(!packs.TryGetValue(item,out decimal old) && before!=0) return null;
                // unitValue is the total value in an existing pack. Its old
                // contents must not determine the weight of new loose units.
                var moved=transfers.Where(t=>t.Pack==item).ToArray();
                decimal increase=item.unitValue-old-moved.Sum(t=>t.To.Weight);
                made-=moved.Length;
                if(increase<0 || made<0 || made==0 && increase!=0) return null;
                decimal value=made==0?0:increase/made;
                return new Part(part.Key,part.Type,made,value,part.Account,value);
            }

            bool Revealed(Batch s,GameItem item,out Part[] parts)
            {
                parts=null;
                var host=Economy.Host(item);
                if(host==null || !Stripped.Contains(host) || !sections.TryGetValue(host,out int previous) ||
                    (Sections(host)&~previous)==0 || !s.Before.ContainsKey(host) || known.Contains(item) ||
                    s.Existing.ContainsKey(item) || !Economy.StageReward(item) ||
                    item.IsTag("BOUGHT_PRICE_TAG") || item.IsTag("RUINED_COMPONENT_TAG") ||
                    item.IsTag(MaterialCompactorHelper.COMPACTED_TAG) || item.FindAllChildItems().Count!=0 ||
                    !GeneralHelper.IsItemEffectivelyOwned(item)) return false;
                parts=Economy.Components(item).ToArray();
                return parts.All(p=>p.Qty>0 && p.UnitBase.HasValue &&
                    (p.Account==A.Raw || p.Account==A.Goods || p.Account==A.Energy));
            }

            // Capture the source while the reward is still inside the body.
            // A post-move count alone cannot distinguish a new module from a
            // transfer of a module the shop already owned.
            internal bool Capture(Batch s,GameItem item)
            {
                if(item==null || Pending!=null || delivered.Contains(item)) return false;
                if(!s.Before.ContainsKey(item))
                {
                    if(!Revealed(s,item,out var parts)) return false;
                    Carried.Add(item,parts);
                }
                Pending=item;
                return true;
            }

            internal bool Delivered(Batch s,GameItem item)
            {
                if(Pending==null || item!=Pending) return false;
                if(Repacked.Contains(item))
                {
                    if(!(item is GameItemElement e) || !e.IsDestroyed() || item.parentInventory!=null) return false;
                }
                else if(item.parentInventory!=s.Output && !s.Overflow.ContainsKey(item)) return false;
                Pending=null;
                return delivered.Add(item);
            }

            static bool Same(GameItem item,Part[] parts)
            {
                if(!GeneralHelper.IsItemEffectivelyOwned(item)) return false;
                var now=Economy.Components(item).ToArray();
                return now.Length==parts.Length && now.All(q=>parts.Any(p=>p.Key==q.Key &&
                    p.Account==q.Account && p.Type==q.Type && p.Qty==q.Qty));
            }

            internal bool Reconcile(Batch s,HashSet<GameItem> remaining,HashSet<GameItem> moved,
                List<Part> inputs,List<Part> outputs,IEnumerable<GameItem> owned)
            {
                var book=s.Book;
                if(Pending!=null || delivered.Any(i=>Repacked.Contains(i)?
                    i.parentInventory!=null:!moved.Contains(i))) return false;
                foreach(var pair in Carried)
                {
                    if(Repacked.Contains(pair.Key)) continue;
                    if(!Same(pair.Key,pair.Value)) return false;
                    // CarryOut can remove the stuck modifier. Weight a new
                    // reward at delivery, after the change to its BASE.
                    outputs.AddRange(Economy.Components(pair.Key));
                }
                foreach(var pair in s.Before)
                    if((moved.Contains(pair.Key) || remaining.Contains(pair.Key)) && !Same(pair.Key,pair.Value))
                        return false;

                // Some sections become visible on the last step of a cycle.
                // Such contents now belong to the shop even if moving them
                // to the output grid will take another night.
                foreach(var item in remaining)
                {
                    if(s.Before.ContainsKey(item) || Economy.FixedPanel(item)) continue;
                    if(!Revealed(s,item,out var parts)) return false;
                    outputs.AddRange(parts);
                }
                var returned=new HashSet<string>();
                foreach(var body in Stripped)
                {
                    if(body==null || !sections.ContainsKey(body) || !s.Before.TryGetValue(body,out var basis) ||
                        moved.Contains(body)) return false;
                    if(!remaining.Contains(body)) continue; // already a consumed input
                    var original=basis[0];
                    if(body.parentInventory!=s.Input || body.uniqueId<=0 || basis.Length!=1 ||
                        !original.Key.StartsWith("item/",StringComparison.Ordinal) ||
                        original.Account!=A.Goods || original.Qty!=1 || !Same(body,basis) ||
                        !book.Lots.TryGetValue(original.Key,out var lot) || lot.Qty!=1 ||
                        lot.Account!=A.Goods || lot.Type!=original.Type || lot.Shell.HasValue ||
                        !returned.Add(original.Key)) return false;
                    var after=Economy.Describe(body);
                    inputs.Add(original);
                    outputs.Add(after);
                }
                if(inputs.Count==0) return false;
                var seen=new HashSet<string>();
                foreach(var product in outputs)
                {
                    bool individual=product.Key.StartsWith("item/",StringComparison.Ordinal) ||
                        product.Key.StartsWith("power/item/",StringComparison.Ordinal);
                    if(individual && !seen.Add(product.Key)) return false;
                    if(!book.Lots.TryGetValue(product.Key,out var existing)) continue;
                    if(existing.Type!=product.Type || existing.Account!=product.Account ||
                        individual && !returned.Contains(product.Key) &&
                        !packs.Keys.Any(i=>Economy.Key(i)==product.Key)) return false;
                }
                // A successful move alone cannot rule out a second item with
                // the same ID or a pre-existing, unpriced stack. Check only
                // affected keys, allowing a body to leave and return once.
                if(known==null) return transfers.Count==0;
                var receipts=outputs.Concat(transfers.Select(t=>t.To)).ToArray();
                var keys=new HashSet<string>(receipts.Select(p=>p.Key));
                var actual=Economy.ComponentCounts(owned??Economy.Stock(),keys);
                foreach(var group in receipts.GroupBy(p=>p.Key))
                {
                    book.Lots.TryGetValue(group.Key,out var old);
                    decimal used=inputs.Concat(transfers.Select(t=>t.From)).Where(p=>p.Key==group.Key).Sum(p=>p.Qty);
                    decimal expected=Math.Max(0,(old?.Qty??0)-used)+group.Sum(p=>p.Qty);
                    var first=group.First();
                    if(old!=null && (old.Account!=first.Account || old.Type!=first.Type) ||
                        !actual.TryGetValue(group.Key,out var quantity) || quantity!=expected ||
                        group.Any(p=>p.Account!=first.Account || p.Type!=first.Type)) return false;
                }
                return true;
            }
        }
    }
}
