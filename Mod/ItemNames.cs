using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    // Never spawn an item to obtain its name. That could assign IDs or consume
    // randomness. The stored key and the CSV always remain language-independent.
    internal static class ItemNames
    {
        static readonly Dictionary<string,string> Labels=new Dictionary<string,string>(StringComparer.Ordinal);
        static readonly Dictionary<string,string> Sold=new Dictionary<string,string>(StringComparer.Ordinal);
        static StringTable table, uiNames, mechanicNames;
        static string bloomberry,gloomberry;
        static Locale locale;
        static string code;
        static bool readSales, warned;
        static readonly char[] Markup={ '<', '>', '{', '}' };
        static readonly string[] Separators={ " · ", " ← ", " → " };

        internal static void Clear()
        {
            code=bloomberry=gloomberry=null; table=uiNames=mechanicNames=null; locale=null; warned=false;
            Labels.Clear(); Sold.Clear(); readSales=false;
        }

        internal static void Prepare()
        {
            // One render can search the entire journal. Resolve each type once
            // per render, and never carry mod or sale names into the next view.
            Labels.Clear(); Sold.Clear(); readSales=false;
            bloomberry=gloomberry=null;
            code=Language=="简体中文"?"zh":"en";
            try
            {
                var target=Language=="Auto"?ModHelper.GetCurrentLocale():null;
                if(target==null)
                {
                    var locales=LocalizationSettings.AvailableLocales.Locales;
                    Locale Find(string id) => locales.FirstOrDefault(x=>x!=null &&
                        id.Equals(x.Identifier.Code,StringComparison.OrdinalIgnoreCase));
                    target=Find(code) ?? (code=="zh" ? Find("zh-Hans") ?? Find("zh-CN") :
                        locales.FirstOrDefault(x=>x!=null && x.Identifier.Code.StartsWith("en-",StringComparison.OrdinalIgnoreCase)));
                }
                if(target!=null) code=target.Identifier.Code;
                if(target!=null && table && locale==target) return;
                locale=target;
                uiNames=mechanicNames=null;
                table=target==null?null:LocalizationSettings.StringDatabase.GetTable("Item",target);
                warned=false;
            }
            catch(Exception ex)
            {
                locale=null; table=uiNames=mechanicNames=null;
                if(!warned) Main.Warn("Item labels: "+ex.Message);
                warned=true;
            }
        }

        static string Plain(string value) =>
            string.IsNullOrWhiteSpace(value) || value.IndexOfAny(Markup)>=0 || value.Any(char.IsControl)
                ? null : value.Trim();

        // Only use verified exceptions to the usual item_{identifier}_name
        // convention. Guessing by dropping arbitrary suffixes conflates items.
        static string Alias(string id)
        {
            switch(id)
            {
                case "bandage_item":
                case "hemostatic_bandage_item":
                case "topical_bandage_item": return id.Substring(0,id.Length-5);
                case "gene_scanner": return "genetic_scanner";
                case "nutrient_tablet": return "hydroponic_nutrient_tablet";
                case "self_refilling_neuroactive_perfume": return "self_refilling_perfume";
                case "lou_locker": return "evidence_box";
                case "beerCase": return "beer_case";
                case "energy_credit_hyp": return "hypertech_power_cell";
                case "rm_access_panel_small": return "rm_access_panel";
                case "rm_anti_tamper_powered": return "rm_anti_tamper";
                default: return null;
            }
        }

        static string Localized(string id)
        {
            string key="item_"+id+"_name";
            // The public directory lookup returns a delegate. Never run it,
            // or call GeneralHelper.GetDisplayNameFromID (it spawns on a miss).
            var factory=DirectoryMaster.GetFactory<GameItem>(id);
            var owner=factory==null?null:ModSourceHelper.FindModByDelegate(factory);
            if(owner!=null)
            {
                if(!owner.IsEnabled || owner.Localization==null) return null;
                string Read(string lang) => owner.Localization.TryGetValue(lang,out var names)
                    && names.TryGetValue(key,out string text)?Plain(text):null;
                return Read(code) ?? (code.StartsWith("zh-",StringComparison.OrdinalIgnoreCase)?Read("zh"):null)
                    ?? (code=="en"?null:Read("en"));
            }
            if(!table) return null;
            // These identifiers have titles in other tables or use a
            // nonstandard key. Respect a mod's table before vanilla aliases.
            if(id=="aug_id_guide" || id=="hand_guide")
            {
                if(!uiNames) uiNames=LocalizationSettings.StringDatabase.GetTable("UI",locale);
                var guide=uiNames?uiNames.GetEntry(id=="hand_guide"?"book_hand_name":"ui_aug_guide_name"):null;
                if(guide!=null && !guide.IsSmart && Plain(guide.LocalizedValue) is string title) return title;
            }
            if(id=="animal_cage")
            {
                if(!mechanicNames) mechanicNames=LocalizationSettings.StringDatabase.GetTable("Mechanic",locale);
                var cage=mechanicNames?mechanicNames.GetEntry("husbandry_cage_name"):null;
                if(cage!=null && !cage.IsSmart && Plain(cage.LocalizedValue) is string title) return title;
            }
            switch(id)
            {
                case "mouse_trap":
                case "vacuum_robot":
                case "feces_small":
                case "feces_large": key="husbandry_"+id+"_name"; break;
                case "feces": key="husbandry_feces_medium_name"; break;
                case "rat_s_m": key="husbandry_rat_name"; break;
                case "animal_feeder": key="livestock_feed_dispenser_name"; break;
            }
            var entry=table.GetEntry(key);
            if(entry==null && Alias(id) is string alias) entry=table.GetEntry("item_"+alias+"_name");
            return entry==null || entry.IsSmart ? null : Plain(entry.LocalizedValue);
        }

        static string Name(string key,string id)
        {
            if(!Labels.TryGetValue(id,out string value))
            {
                try { value=Localized(id); }
                catch(Exception) { value=null; }
                Labels[id]=value;
            }
            // A later sale may use the filled product name. Do not apply
            // that snapshot to a receipt whose contents are unknown.
            if(value==null && id=="wine_bottle") return T("bottlePlain");
            if(value!=null || Language!="Auto" || !PlayerStore.HasInstance) return value;

            // These snapshots have no locale tag. Use them only in Follow game
            // mode. A sale's instance name must never leak to another batch.
            var store=PlayerStore.Instance;
            if(!readSales && key.StartsWith("item/",StringComparison.Ordinal))
            {
                readSales=true;
                if(store.soldItemsTracker!=null)
                    foreach(var sale in store.soldItemsTracker)
                        if(sale!=null && Plain(sale.itemName) is string label)
                            Sold["item/"+sale.itemUniqueId+"/"+sale.itemId]=label;
            }
            if(Sold.TryGetValue(key,out string sold)) return sold;
            return store.itemDisplayNameCache!=null && store.itemDisplayNameCache.TryGetValue(id,out string cached)
                ? Plain(cached) : null;
        }

        // CassetteHelper.GetCassetteId in 1.0.1.5 uses 1..14 and an
        // optional condition suffix. Never run an item factory for a title.
        static string Tape(string id)
        {
            if(id.Length<9 || id.Length>11 || !id.StartsWith("cassette",StringComparison.Ordinal)) return null;
            char last=id[id.Length-1];
            bool worn=last=='l' || last=='d';
            string track=id.Substring(8,id.Length-8-(worn?1:0));
            if(track.Length==0 || track[0]=='0' || !int.TryParse(track,NumberStyles.None,
                CultureInfo.InvariantCulture,out int n) || n<1 || n>14) return null;
            return T(!worn?"lotTape":last=='l'?"tapeDamaged":"tapeCorrupt",n);
        }

        internal static string Lot(string key,int depth=0)
        {
            if(string.IsNullOrEmpty(key)) return "";
            if(depth>3) return key;
            if(key==Book.CommissaryKey) return T("commissaryBalance");
            if(key.StartsWith("power/",StringComparison.Ordinal)) return T("lotEnergy",Lot(key.Substring(6),depth+1));
            if(key.StartsWith("print/",StringComparison.Ordinal)) return T("lotPrint",Lot(key.Substring(6),depth+1));
            if(key.StartsWith("dismantle/stage#",StringComparison.Ordinal)) return T("lotStage",key.Substring(16));
            if(key.StartsWith("dismantle/batch#",StringComparison.Ordinal)) return T("lotDismantle",key.Substring(16));
            int hash=key.LastIndexOf('#');
            if(hash>0 && hash<key.Length-1 && int.TryParse(key.Substring(hash+1),NumberStyles.None,
                CultureInfo.InvariantCulture,out int batch) && batch>0)
            {
                if(key.StartsWith("deconstruct/batch/",StringComparison.Ordinal)) return T("lotMachineStrip",batch);
                if(key.StartsWith("recycle/batch/",StringComparison.Ordinal)) return T("lotMachineRecycle",batch);
                if(key.StartsWith("card.write/batch#",StringComparison.Ordinal)) return T("lotCardWrite",batch);
                if(key.StartsWith("module.restore/batch#",StringComparison.Ordinal)) return T("lotModuleRepair",batch);
                if(key.StartsWith("module.strip/batch#",StringComparison.Ordinal)) return T("lotModuleStrip",batch);
                if(key.StartsWith("furnace/batch#",StringComparison.Ordinal)) return T("lotFurnace",batch);
                if(key.StartsWith("recipe#",StringComparison.Ordinal)) return T("lotRecipe",batch);
            }
            if(key.StartsWith("water.batch#",StringComparison.Ordinal)) return T("lotWaterBatch",key.Substring(12));
            if(key.StartsWith("recycle/progress/",StringComparison.Ordinal)) return T("lotRecycle",Lot(key.Substring(17),depth+1));
            if(key.StartsWith("grow/",StringComparison.Ordinal))
            {
                var ids=key.Split('/');
                if(ids.Length==3) return T("lotGrowth",ids[1],ids[2]);
            }
            bool pool=key.StartsWith("pool/",StringComparison.Ordinal);
            if(!pool && !key.StartsWith("item/",StringComparison.Ordinal)) return key;
            int split=pool?4:key.IndexOf('/',5);
            if((!pool && split<=5) || split==key.Length-1) return key;
            string id=key.Substring(split+1);
            string name=Name(key,id)??Tape(id);
            // Keep the numeric ID at the end, where both index compactors
            // preserve it. The raw key stays available for search and audit.
            if(name==null) name=id.Replace('_',' ');
            return pool?name:name+"  #"+key.Substring(5,split-5);
        }

        internal static string At(Book book,string key,int index=-1)
        {
            if(book==null || string.IsNullOrEmpty(key) || !key.EndsWith("/wine_bottle",StringComparison.Ordinal))
                return Lot(key);
            var stage=book.BottleAt(key,index<0?book.Journal.Count-1:index,out string product);
            string name;
            switch(stage)
            {
                case BottleStage.Empty: name=T("bottleEmpty"); break;
                case BottleStage.Filled: name=T("bottleFilled"); break;
                case BottleStage.Fermenting: name=T("bottleWip"); break;
                case BottleStage.Finished:
                    string ProductName()
                    {
                        try
                        {
                            var entry=table && product!=null?table.GetEntry("item_"+product+"_name"):null;
                            if(entry!=null && !entry.IsSmart && Plain(entry.LocalizedValue) is string known) return known;
                        }
                        catch(Exception) { }
                        return T("bottleDone");
                    }
                    name=product=="wine_bloomberry"?bloomberry??(bloomberry=ProductName()):
                        product=="wine_gloomberry"?gloomberry??(gloomberry=ProductName()):T("bottleDone");
                    break;
                default: return Lot(key);
            }
            return name+"  #"+key.Substring(5,key.IndexOf('/',5)-5);
        }

        internal static string Short(string text,int max=21)
        {
            if(max<3) return text.Length<=max?text:"…";
            if(text.Length<=max) return text;
            int retain=Math.Min(max/2,14);
            int left=max-retain-1,right=text.Length-retain;
            if(char.IsHighSurrogate(text[left-1])) left--;
            if(char.IsLowSurrogate(text[right])) right++;
            return text.Substring(0,left)+"…"+text.Substring(right);
        }

        static int Units(string text) => text.Sum(c=>c>255?2:1);

        // Compact only the index. The voucher, search and tooltip retain the
        // full names. A middle crop can hide the direction of a transfer or
        // the only identifying digits of a multi-item receipt.
        internal static string Brief(string details,int width=29)
        {
            if(Units(details)<=width) return details;
            string Side(string value,int budget)
            {
                var list=value.Split(new[]{" · "},StringSplitOptions.None);
                string label=list[0];
                if(label.EndsWith(" ×1",StringComparison.Ordinal)) label=label.Substring(0,label.Length-3);
                int n=label.LastIndexOf("  #",StringComparison.Ordinal);
                string suffix=n>0?label.Substring(n+1):"";
                if(n>0) label=label.Substring(0,n);
                if(list.Length>1) suffix+=" +"+(list.Length-1);
                if(Units(label)+Units(suffix)<=budget) return label+suffix;
                int remain=budget-Units(suffix)-2,i=0;
                while(i<label.Length && (remain-=label[i]>255?2:1)>=0) i++;
                if(i>0 && char.IsHighSurrogate(label[i-1])) i--;
                if(i==0 && suffix.Length>0) return suffix.Trim();
                if(suffix.Length==0) return Short(label,Math.Max(3,budget/2));
                return label.Substring(0,i)+"…"+suffix;
            }
            foreach(var op in new[]{" -> "," <- "," · "})
            {
                int at=details.IndexOf(op,StringComparison.Ordinal);
                if(at<=0) continue;
                int available=width-Units(op);
                string a=details.Substring(0,at),b=details.Substring(at+op.Length);
                int left=Math.Max(available-Math.Min(available,Units(b)),Math.Min(Units(a),available/2));
                return Side(a,left)+op+Side(b,available-left);
            }
            return Side(details,width);
        }

        // Only positive quantities and the craft log's explicit used/available
        // counts have a defined meaning here. Keep the original precision.
        static bool TraceUnits(string text)
        {
            int slash=text.IndexOf('/');
            var format=CultureInfo.InvariantCulture;
            if(slash<0) return decimal.TryParse(text,NumberStyles.AllowDecimalPoint,format,out decimal n) && n>0;
            return int.TryParse(text.Substring(0,slash),NumberStyles.None,format,out int used) && used>0 &&
                int.TryParse(text.Substring(slash+1),NumberStyles.None,format,out int available) && used<=available;
        }

        // These cells represent one lot, even if its own label contains a dot
        // or an arrow. Reserve the quantity and ID before shortening the name.
        internal static string IndexLabel(string label,string units,int width)
        {
            if(Units(label)+Units(units)<=width) return label+units;
            if(Units(units)>width-4) units=" ×…";
            int budget=width-Units(units);
            int id=label.LastIndexOf("  #",StringComparison.Ordinal);
            int tail=id<0?budget/2:Math.Max(budget/2,label.Length-id-1);
            int left=0,right=label.Length,room=Math.Min(tail,budget-2);
            while(right>0 && (room-=label[right-1]>255?2:1)>=0) right--;
            if(right<label.Length && char.IsLowSurrogate(label[right])) right++;
            string suffix=label.Substring(right)+units;
            room=width-Units(suffix)-2;
            while(left<right && (room-=label[left]>255?2:1)>=0) left++;
            if(left>0 && char.IsHighSurrogate(label[left-1])) left--;
            return label.Substring(0,left)+"…"+suffix;
        }

        internal static string Details(string raw,Book book=null,int index=-1) =>
            Details(raw,book,index,null,out _);

        internal static string Details(string raw,Book book,int index,string exact,out string units)
        {
            units="";
            if(string.IsNullOrEmpty(raw)) return "";
            bool found=false;
            var parts=raw.Split(Separators,StringSplitOptions.None);
            int offset=0;
            var result=new System.Text.StringBuilder();
            foreach(string p in parts)
            {
                if(offset!=0)
                {
                    char op=raw[offset+1];
                    result.Append(op=='←'?" <- ":op=='→'?" -> ":" · ");
                    offset+=3;
                }
                int n=p.LastIndexOf(" ×",StringComparison.Ordinal);
                string key=n<0?p:p.Substring(0,n);
                // A finish can mention the same unquantified job and its
                // quantified output. Two explicit quantities are ambiguous.
                if(n>0 && key==exact)
                {
                    units=!found && TraceUnits(p.Substring(n+2))?p.Substring(n):"";
                    found=true;
                }
                // Finish uses the same key as job and output. Show the
                // previous state on the input side of this one voucher.
                int at=index;
                if(book!=null && index>=0 && index<book.Journal.Count && offset==0 &&
                    book.Journal[index].Id.StartsWith("wine.finish#",StringComparison.Ordinal)
                    && raw==key+" → "+key+" ×1") at--;
                result.Append(at<0?Lot(key):At(book,key,at));
                if(n>=0) result.Append(p.Substring(n));
                offset+=p.Length;
            }
            return result.ToString();
        }
    }
}
