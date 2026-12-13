using System;
using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static void WholesaleAndValues()
        {
            FreeTrades();
            var b = Start();
            var wine = WineBottle(1);
            wine.tags["BOUGHT_PRICE_TAG"] = 41;
            var partial = Stock.Add("used",1,7,62);
            var full = Stock.Add("new",1,14,63);
            foreach (var item in new[]{partial,full})
            {
                item.tags["BOUGHT_PRICE_TAG"] = 23;
                item.tags[UseCountHelper.USE_COUNT_ITEM_TAG] = 1;
                item.tags[UseCountHelper.MAX_USE_COUNT_INT] = 10;
                item.tags[UseCountHelper.CURRENT_USE_COUNT_INT] = item==partial ? 5 : 10;
            }
            Economy.Import(b);
            Check(b.Lots[Economy.Key(wine)].Estimated && b.Lots[Economy.Key(wine)].Cost==10 &&
                b.Lots[Economy.Key(wine)].Account==A.Wip, "old bottle tag cannot price a fermented batch");
            Check(b.Lots[Economy.Key(partial)].Estimated && b.Lots[Economy.Key(partial)].Cost==7 &&
                !b.Lots[Economy.Key(full)].Estimated && b.Lots[Economy.Key(full)].Cost==23,
                "current use count and maximum distinguish an intact price tag from a consumed supply");
            b = Start();
            var paper = Stock.Add("paper", 3, 7);
            var bundle = Stock.Add("package", 4, 24);
            bundle.tags[MaterialCompactorHelper.COMPACTED_TAG] = 1;
            var lamp = Stock.Add("black_lamp", 1, 10, 51);
            lamp.mayStackItemFunc = new object();
            lamp.tags["BOUGHT_PRICE_TAG"] = 13;
            var other = Stock.Add("unknown", 1, 5, 52);
            other.mayStackItemFunc = new object();
            other.tags["BOUGHT_PRICE_TAG"] = 100;
            Economy.Import(b);
            Check(b.Lots["pool/paper"].Cost == 21 && Economy.Describe(paper).Weight == 7
                && b.Lots["pool/package"].Cost == 24, "stack BASE per unit, pack BASE per bundle");
            Check(Economy.Key(lamp) == "item/51/black_lamp" && b.Lots[Economy.Key(lamp)].Cost == 13
                && !b.Lots[Economy.Key(lamp)].Estimated && b.Lots["pool/unknown"].Cost == 5,
                "known nonstackable lamp has individual price, unknown predicate never invoked");
            b = Start();
            lamp = Stock.Add("black_lamp", 1, 7, 51);
            lamp.mayStackItemFunc = new object();
            var pooled = new Part("pool/black_lamp", "black_lamp");
            b.Import(pooled, 7);
            Economy.Audit(b);
            Check(b.Journal.Count == 2 && Economy.Key(lamp) == pooled.Key, "existing lamp pool stays intact");
            b.Use("gone", pooled, A.Loss);
            Check(Economy.Key(lamp) == "item/51/black_lamp", "lamp switches after legacy pool empties");

            b = Start();
            var t = typeof(Economy);
            Call(t, "Wholesale", "Prefix");
            Call(t, "WholesaleQuote", "Postfix", 23);
            Call(t, "WholesaleQuote", "Postfix", 999);
            Store.playerCash -= 23;
            Store.runStats.stockSpent = 24;
            var rolls = Stock.Add("roll", 4, 2);
            var box = Stock.Add("box", 1, 10, 17);
            var child = box.children.Add("card", 1, 5, 18);
            Call(t, "Purchase", "Postfix", rolls, 8);
            Call(t, "Purchase", "Postfix", box, 11);
            Call(t, "Purchase", "Postfix", child, 5);
            rolls.unitCount = 0;
            rolls.Destroy();
            child.MoveTo(Stock);
            Call(t, "Wholesale", "Postfix");
            Call(t, "Wholesale", "Postfix");
            Call(t, "Wholesale", "Finalizer");
            Check(b.Journal.Count == 2 && b.Cash == 77 && b.Lots.Count == 3
                && b.Lots["pool/roll"].Qty == 4 && b.Lots["pool/roll"].Net == 8
                && b.Lots[Economy.Key(child)].Net == 5 && b.Lots[Economy.Key(box)].Net == 10,
                "wholesale preserves quantity before merge, records child once and actual checkout total");
            Call(t, "Wholesale", "Prefix");
            Call(t, "WholesaleQuote", "Postfix", 15);
            Store.playerCash -= 12;
            Store.runStats.stockSpent += 15;
            Call(t, "Purchase", "Postfix", Stock.Add("chip"), 15);
            Call(t, "Wholesale", "Postfix");
            Call(t, "Wholesale", "Finalizer");
            Check(b.Cash == 65 && b.Lots["pool/chip"].Net == 12
                && b.Journal.Count(e => e.Kind == Kind.Issue) == 1, "wholesale conflicting quote flags actual spend");
            Call(t, "Wholesale", "Prefix");
            Call(t, "Purchase", "Postfix", Stock.Add("void"), 8);
            Call(t, "Wholesale", "Finalizer");
            Store.playerCash -= 6;
            Store.runStats.stockSpent += 6;
            Call(t, "Purchase", "Postfix", Stock.Add("normal"), 6);
            Check(b.Cash == 59 && !b.Lots.ContainsKey("pool/void") && b.Lots["pool/normal"].Net == 6,
                "wholesale aborted checkout does not capture next purchase");
            Call(t, "Wholesale", "Prefix");
            var next = Start();
            Call(t, "Purchase", "Postfix", Stock.Add("stale"), 7);
            Call(t, "Wholesale", "Postfix");
            Call(t, "Wholesale", "Finalizer");
            Check(next.Journal.Count == 1 && b.Cash == 59, "receipt cannot cross book boundary");
        }

        static void FreeTrades()
        {
            var t=typeof(Economy);
            void Free(GameItem item)=>Call(t,"Purchase","Postfix",item,0);
            var b=Start();
            var first=Stock.Add("water",1,10,804);
            var second=Stock.Add("water",1,10,805);
            Free(first); Free(first); Free(second);
            Check(b.Lots.Count==2 && b.Journal.Count==3 && b.Cash==100,
                "two free numbered units and one repeated notification");
            b=Reload(b);
            Free(first);
            Sale(first,0); Sale(first,0);
            b=Reload(b);
            Sale(first,0);
            Check(!b.Lots.ContainsKey(Economy.Key(first)) && b.Journal.Count==4 && !b.Journal.Last().Missing,
                "numbered zero-price purchase and sale observations survive reload");
            Free(first); Sale(first,0);
            Check(b.Journal.Count==6 && b.Lots.Count==1,"zero-price resale after same-day reacquisition");
            b=Start();
            var root=Stock.Add("roll");
            var another=Stock.Add("roll");
            Free(root); Free(root); Free(another); Free(root);
            Check(b.Lots["pool/roll"].Qty==2 && b.Journal.Count==3,
                "free pooled receipts distinguish physical objects");
            Sale(root,0); Sale(root,0);
            Check(b.Lots["pool/roll"].Qty==1 && b.Journal.Count==4,
                "repeated free handover cannot consume another unit from the pool");
            Free(root); Sale(root,0); Sale(another,0); Sale(root,0);
            Check(b.Journal.Count==7 && b.Lots.Count==0 && b.Cash==100,
                "another pooled unit and a second receipt are distinct");
            b=Start();
            Call(t,"Wholesale","Prefix");
            Call(t,"WholesaleQuote","Postfix",0);
            Free(Stock.Add("voucher",1,8,118));
            Call(t,"Wholesale","Postfix");Call(t,"Wholesale","Postfix");Call(t,"Wholesale","Finalizer");
            Check(b.Journal.Count==2 && b.Lots.Single().Value.Qty==1,
                "free wholesale finalizes only once");
        }

        static Book Legacy(out GameItem[] tapes)
        {
            var b = Start();
            var player = EmporiumEntry.Instance.cassettePlayer = new GameInventory().Add("player");
            tapes = Enumerable.Range(3, 4).Select(n => player.children.Add("cassette" + n + "d", 1, 35, n + 5)).ToArray();
            b.Close(1, 100);
            b.Journal.Last().Model = 1;
            return Reload(b);
        }

        static void StockUpgrades()
        {
            var b = Legacy(out var tapes);
            var hidden = EmporiumEntry.Instance.hidden;
            var bought = hidden.Add("collectible", 1, 31, 12);
            bought.tags["BOUGHT_PRICE_TAG"] = 23;
            var previous = hidden.Add("previous", 1, 99, 13);
            b.Gift("old", Economy.Describe(previous));
            b.Use("old.gone", Economy.Describe(previous), A.Loss);
            Stock.Add("unexpected", 1, 4, 14);
            EmporiumEntry.Instance.offsite.Add("offsite", 1, 4, 15);
            hidden.Add("pooled", 4, 9);
            Economy.Resume(b);
            int n = b.Journal.Count;
            b = Reload(b);
            Economy.Resume(b);
            Check(n == b.Journal.Count && b.Lots.Count == 5 && b.Cash == 100
                && b.Balance(A.Capital) == -263 && b.Balance(A.Suspense) == 0,
                "v1 direct upgrade covers newly visible stock once without touching unexplained items");
            Check(b.Lots[Economy.Key(tapes[0])].Estimated && b.Lots[Economy.Key(bought)].Cost == 23
                && !b.Lots[Economy.Key(bought)].Estimated && !b.Lots.ContainsKey(Economy.Key(previous)),
                "v1 opening price respected and historical zero-cost key not recreated");

            b = Legacy(out tapes);
            Economy.Audit(b);
            b.Close(2, 100);
            b.Journal.Last().Model = 2; // Historical v0.2 audit snapshot.
            string old = Storage.Encode(b, null, null);
            var saved = b.Journal.Last();
            Check(b.Balance(A.Suspense) == -140 && saved.Missing, "v2 audit reproduces starter tape discrepancy");
            Economy.Resume(b);
            var correction = b.Journal.Last();
            Check(b.Cash == 100 && b.Lots.Count == 4 && b.Balance(A.Goods) == 140 && b.Balance(A.Suspense) == 0
                && b.Balance(A.Capital) == -240 && correction.Lines.Count == 4 && correction.Estimated
                && !correction.Missing && correction.Day == 3 && saved.Missing,
                "v2 starter set correction changes equity alone and preserves previous seal");
            Check(new ShopSummary(b,3,3).Differences().All(x=>x.Effect==0 &&
                ShopSummary.Contribution(correction,x.Accounts)==0),
                "a noncash opening correction is not an owner payment or unknown receipt");
            b = Reload(b);
            Economy.Resume(b);
            Economy.Audit(b);
            b.Close(3, 100);
            var today = new Report(b, 3, 3);
            Check(!new Report(b, 2, 2).Verified && today.Verified && today.Estimated && today.Profit == 0
                && today.BridgeCheck == 0 && b.Journal.Count(e => e.Id.StartsWith("stock.correction/")) == 1,
                "correction stable across reload, no profit or cash flow");
            Check(today.CountedBalance==0 && today.CorrectedOpening==140 &&
                new ShopSummary(b,2,3).Differences().All(x=>x.Effect==0) &&
                new ShopSummary(b,3,3).Differences().All(x=>x.Effect==0),
                "corrected opening stays off the cash bridge after closing and restoring");
            b = Main.Current = Storage.Decode(old, b.Run, null);
            tapes[0].tags["BOUGHT_PRICE_TAG"] = 1;
            Economy.Resume(b);
            Check(b.Balance(A.Suspense) == -140, "a purchased tape prevents group correction");
            tapes[0].tags.Clear();
            tapes[1].unitValue = 99;
            Economy.Resume(b);
            Check(b.Balance(A.Suspense) == -140, "mismatched amount prevents correction");
            tapes[1].unitValue = 35;
            b.BaseReceipt("other", new Part("pool/other", "other"), 31);
            Economy.Resume(b);
            Check(b.Balance(A.Suspense) == -31, "unrelated overage remains in suspense");
            b = Main.Current = Storage.Decode(old, b.Run, null);
            tapes[1].MoveTo(Stock);
            Economy.Resume(b);
            Check(b.Balance(A.Suspense) == -140, "relocated tape remains unresolved");
            b = Start();
            b.Close(1, 100);
            EmporiumEntry.Instance.hidden.Add("newly_hidden", 1, 10, 1);
            Economy.Resume(b);
            Check(b.Lots.Count == 0, "ordinary v2 save does not admit unrecorded inventory");
        }
    }
}
