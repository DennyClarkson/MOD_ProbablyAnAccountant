using System;
using System.Collections.Generic;
using System.Linq;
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
        static StringTable table;
        static string code;
        static readonly char[] Markup={ '<', '>', '{', '}', '\r', '\n' };
        static readonly string[] Separators={ " · ", " ← ", " → " };

        internal static void Clear()
        {
            code=null; table=null; Labels.Clear();
        }

        internal static void Prepare()
        {
            string wanted=Language=="简体中文" || Language=="Auto" && T("tab")=="会计"?"zh":"en";
            if(code==wanted) return;
            Clear();
            code=wanted;
            try
            {
                var locales=LocalizationSettings.AvailableLocales.Locales;
                var locale=locales.FirstOrDefault(x=>x.Identifier.Code.Equals(wanted=="zh"?"zh-Hans":"en",StringComparison.OrdinalIgnoreCase))
                    ??locales.FirstOrDefault(x=>x.Identifier.Code.StartsWith(wanted,StringComparison.OrdinalIgnoreCase));
                if(locale!=null) table=LocalizationSettings.StringDatabase.GetTable("Item",locale);
            }
            catch(Exception ex) { Main.Warn("Item labels: "+ex.Message); }
        }

        static string Name(string id)
        {
            if(!table || id.Length==0) return null;
            if(!Labels.TryGetValue(id,out string value))
            {
                try
                {
                    var entry=table.GetEntry("item_"+id+"_name");
                    if(entry!=null && !entry.IsSmart) value=entry.LocalizedValue;
                    if(string.IsNullOrWhiteSpace(value) || value.IndexOfAny(Markup)>=0) value=null;
                }
                catch(Exception) { value=null; }
                Labels[id]=value;
            }
            return value;
        }

        internal static string Lot(string key,int depth=0)
        {
            if(string.IsNullOrEmpty(key)) return "";
            if(depth>3) return key;
            if(key.StartsWith("power/",StringComparison.Ordinal)) return T("lotEnergy",Lot(key.Substring(6),depth+1));
            if(key.StartsWith("print/",StringComparison.Ordinal)) return T("lotPrint",Lot(key.Substring(6),depth+1));
            if(key.StartsWith("recycle/progress/",StringComparison.Ordinal)) return T("lotRecycle",Lot(key.Substring(17),depth+1));
            if(key.StartsWith("grow/",StringComparison.Ordinal))
            {
                var ids=key.Split('/');
                if(ids.Length==3) return T("lotGrowth",ids[1],ids[2]);
            }
            if(key.StartsWith("pool/",StringComparison.Ordinal)) return Name(key.Substring(5))??key;
            if(!key.StartsWith("item/",StringComparison.Ordinal)) return key;
            int split=key.IndexOf('/',5);
            if(split<=5) return key;
            string id=key.Substring(split+1);
            string name=Name(id);
            if(name==null && (id=="cassette3d" || id=="cassette4d" || id=="cassette5d" || id=="cassette6d"))
                name=T("lotTape",id.Substring(8).ToUpperInvariant());
            return name==null?key:name+"  #"+key.Substring(5,split-5);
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

        // Compact only the index. The voucher, search and tooltip retain the
        // full names. A middle crop can hide the direction of a transfer or
        // the only identifying digits of a multi-item receipt.
        internal static string Brief(string details,int width=29)
        {
            int Units(string s) => s.Sum(c => c>255 ? 2 : 1);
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

        internal static string Details(string raw)
        {
            if(string.IsNullOrEmpty(raw)) return "";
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
                result.Append(n<0?Lot(p):Lot(p.Substring(0,n))+p.Substring(n));
                offset+=p.Length;
            }
            return result.ToString();
        }
    }
}
