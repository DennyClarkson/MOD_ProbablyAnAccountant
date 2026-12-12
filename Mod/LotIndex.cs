using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ProbablyAccountant
{
    // A view preference only. Journal order and CSV output stay chronological.
    internal enum LotOrder { Id, Net, Name, Quantity }

    internal static class LotIndex
    {
        // Power and work in progress can have sub-cent quantities. Display
        // those units independently of the two-decimal currency formatter.
        internal static string Units(decimal value) =>
            value.ToString("#,##0.############################",CultureInfo.InvariantCulture);

        // An average is a display aid. Do not price a sale from it or imply
        // that a partially known cost pool has a verified unit cost.
        internal static string UnitValue(Lot lot)
        {
            if(lot.Missing || lot.Qty<=0) return null;
            if(lot.Net==0) return "0";
            if(lot.Qty<1 && lot.Net>decimal.MaxValue*lot.Qty) return null;
            decimal unit=lot.Net/lot.Qty;
            return unit<.0001m?"<0.0001":Units(decimal.Round(unit,4,MidpointRounding.AwayFromZero));
        }

        static bool Digit(char c) => c>='0' && c<='9';

        // Compare whole digit runs without converting them to a bounded integer.
        // Keep the path prefix, so power/item/40 and item/40 remain separate.
        static int Natural(string a,string b)
        {
            int i=0,j=0;
            while(i<a.Length && j<b.Length)
            {
                if(!Digit(a[i]) || !Digit(b[j]))
                {
                    int diff=a[i++]-b[j++];
                    if(diff!=0) return diff;
                    continue;
                }
                int left=i,right=j;
                while(i<a.Length && Digit(a[i])) i++;
                while(j<b.Length && Digit(b[j])) j++;
                int padding=(i-left)-(j-right);
                while(left<i && a[left]=='0') left++;
                while(right<j && b[right]=='0') right++;
                int length=(i-left)-(j-right);
                if(length!=0) return length;
                int digits=string.CompareOrdinal(a,left,b,right,i-left);
                if(digits!=0) return digits;
                if(padding!=0) return padding;
            }
            return (a.Length-i)-(b.Length-j);
        }

        static readonly IComparer<string> Ids=Comparer<string>.Create(Natural);

        internal static List<KeyValuePair<string,Lot>> Sort(IEnumerable<KeyValuePair<string,Lot>> matches,
            LotOrder order,Func<string,string> label)
        {
            // OrderBy computes the localized name once per matching lot. Other
            // modes need no name lookup here, even when paging through a large book.
            switch(order)
            {
                case LotOrder.Net:
                    return matches.OrderByDescending(p=>p.Value.Missing && p.Value.Cost==0
                        ? (decimal?)null : p.Value.Net).ThenBy(p=>p.Key,Ids).ToList();
                case LotOrder.Quantity:
                    return matches.OrderByDescending(p=>p.Value.Qty).ThenBy(p=>p.Key,Ids).ToList();
                case LotOrder.Name:
                    return matches.OrderBy(p=>label(p.Key).ToUpperInvariant(),Ids)
                        .ThenBy(p=>p.Key,Ids).ToList();
                default:
                    return matches.OrderBy(p=>p.Key,Ids).ToList();
            }
        }
    }
}
