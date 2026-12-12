using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    internal static partial class OtherProduction
    {
        // One night can finish several bodies and stop part way through the
        // next. The engine uses one power draw and one output grid. Keep a
        // single cost pool for that invocation, including any body still in use.
        sealed class NightSalvage
        {
            internal readonly HashSet<GameItem> Stripped=new HashSet<GameItem>();
            internal readonly Dictionary<GameItem,Part[]> Carried=new Dictionary<GameItem,Part[]>();
            readonly HashSet<GameItem> delivered=new HashSet<GameItem>();
            GameItem pending;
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

            internal Part Material(GameItem item,Part part,decimal before,decimal made)
            {
                if(item.parentInventory==null || before==0 && known?.Contains(item)==true ||
                    item.FindAllChildItems().Count!=0 ||
                    part.Account!=A.Raw && part.Account!=A.Goods) return null;
                if(!packs.TryGetValue(item,out decimal old))
                    return before==0 || !item.IsTag(MaterialCompactorHelper.COMPACTED_TAG)?part:null;
                // unitValue is the total value in an existing pack. Its old
                // contents must not determine the weight of new loose units.
                if(!item.IsTag(MaterialCompactorHelper.COMPACTED_TAG) || item.unitValue<old) return null;
                decimal value=(item.unitValue-old)/made;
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
                if(item==null || pending!=null || delivered.Contains(item)) return false;
                if(!s.Before.ContainsKey(item))
                {
                    if(!Revealed(s,item,out var parts)) return false;
                    Carried.Add(item,parts);
                }
                pending=item;
                return true;
            }

            internal bool Delivered(Batch s,GameItem item)
            {
                if(pending==null || item!=pending || item.parentInventory!=s.Output) return false;
                pending=null;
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
                List<Part> inputs,List<Part> outputs)
            {
                var book=s.Book;
                if(pending!=null || delivered.Any(i=>i.parentInventory!=s.Output || !moved.Contains(i))) return false;
                foreach(var pair in Carried)
                {
                    if(!Same(pair.Key,pair.Value)) return false;
                    outputs.AddRange(pair.Value);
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
                if(known==null || outputs.Count==0) return true;
                var keys=new HashSet<string>(outputs.Select(p=>p.Key));
                var actual=Economy.ComponentCounts(Economy.Stock(),keys);
                foreach(var group in outputs.GroupBy(p=>p.Key))
                {
                    book.Lots.TryGetValue(group.Key,out var old);
                    decimal used=inputs.Where(p=>p.Key==group.Key).Sum(p=>p.Qty);
                    decimal expected=Math.Max(0,(old?.Qty??0)-used)+group.Sum(p=>p.Qty);
                    var first=group.First();
                    if(!actual.TryGetValue(group.Key,out var quantity) || quantity!=expected ||
                        group.Any(p=>p.Account!=first.Account || p.Type!=first.Type)) return false;
                }
                return true;
            }
        }
    }
}
