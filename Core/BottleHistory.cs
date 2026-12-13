using System;
using System.Globalization;

namespace ProbablyAccountant
{
    internal enum BottleStage { Unknown, Empty, Filled, Fermenting, Finished }

    internal sealed partial class Book
    {
        // Display the last evidenced stage of this numbered bottle at the
        // voucher, never its current in-game tags. Unknown is deliberately
        // neutral: a receipt alone does not tell us what was inside.
        internal BottleStage BottleAt(string key,int index)=>BottleAt(key,index,out _);

        internal BottleStage BottleAt(string key,int index,out string product)
        {
            product=null;
            const string suffix = "/wine_bottle";
            if (index < 0 || index >= Journal.Count || string.IsNullOrEmpty(key)
                || !key.StartsWith("item/", StringComparison.Ordinal) || !key.EndsWith(suffix, StringComparison.Ordinal)
                || key.Length <= 5 + suffix.Length
                || !int.TryParse(key.Substring(5, key.Length - 5 - suffix.Length),
                    NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id <= 0)
                return BottleStage.Unknown;

            // PreviousMentions stops at a gap and also checks exact keys after
            // the hash lookup. A sale or confirmed whole-item loss shows the
            // stage immediately before removal, only for that voucher.
            foreach (int i in PreviousMentions(key, index + 1))
            {
                var e = Journal[i];
                if (e.Kind == Kind.Impairment || i == index && (e.Kind == Kind.Sell ||
                    e.StockExit && e.Item == key + " ×1")) continue;
                bool Is(string tag) => e.Id.StartsWith(tag + "#", StringComparison.Ordinal);
                if (e.Kind == Kind.Start && Is("wine.start") && e.Item.EndsWith(" → " + key, StringComparison.Ordinal))
                    return BottleStage.Fermenting;
                if (e.Kind == Kind.Move && (Is("liquid.tap/fill") || Is("liquid.tap/mix")) && e.Item == key)
                    return BottleStage.Filled;
                if (e.Kind == Kind.Use && Is("liquid.drain") && e.Item == key) return BottleStage.Empty;
                if (e.Kind == Kind.Move && e.Id.StartsWith("liquid.move/", StringComparison.Ordinal))
                {
                    if (e.Item.EndsWith(" → " + key, StringComparison.Ordinal)) return BottleStage.Filled;
                    if (e.Item.StartsWith(key + " → ", StringComparison.Ordinal))
                        return e.Id.Contains("/empty#") ? BottleStage.Empty : BottleStage.Filled;
                }
                if (e.Kind == Kind.Move && Is("wine.water") && e.Item.EndsWith(" → " + key, StringComparison.Ordinal))
                    return BottleStage.Filled;
                if (e.Kind == Kind.Finish && (Is("water.collect") || Is("water.collect/fill") || Is("water.purify"))
                    && e.Item.EndsWith(" → " + key, StringComparison.Ordinal))
                    return BottleStage.Filled;
                if ((e.Kind == Kind.Finish || e.Kind == Kind.Base) && Is("wine.finish")
                    && e.Item == key + " → " + key + " ×1")
                {
                    // Use the proven name only from this exact finish.
                    if(e.Id.EndsWith("/bloomberry",StringComparison.Ordinal)) product="wine_bloomberry";
                    if(e.Id.EndsWith("/gloomberry",StringComparison.Ordinal)) product="wine_gloomberry";
                    return BottleStage.Finished;
                }
                if (e.Kind == Kind.Use && (Is("wine.discard") || Is("personal.drink"))
                    && e.Item == key + " ×1") return BottleStage.Empty;
                break;
            }
            return BottleStage.Unknown;
        }
    }
}
