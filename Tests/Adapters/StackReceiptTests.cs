using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    class SlotMarker { public void StackItemUnchecked() { } }

    static partial class AdapterTests
    {
        static GameItem Paper(int qty, int value = 4, bool owned = true)
        {
            var item = Stock.Add("paper", qty, value);
            item.mayStackItemFunc = new object();
            if (!owned) item.MoveTo(null);
            return item;
        }

        static void MergeStack(GameItem source, GameItem target, int amount = -1)
        {
            object[] args = { source, target, amount, null };
            CraftHook("StackReceipt", "Prefix", args);
            int moved = amount == -1 ? source.unitCount : amount;
            target.unitCount += moved;
            source.unitCount -= moved;
            if (source.unitCount == 0) source.MoveTo(null);
            CraftHook("StackReceipt", "Postfix", args[3]);
        }

        static void PlaceRecipe(GameItem input, Action use, Action place, params GameItem[] products)
        {
            object[] delivery = { null };
            object[] craft = { input == null ? new List<GameItem>() : new List<GameItem> { input }, null };
            CraftHook("RecipeDelivery", "Prefix", delivery);
            CraftHook("Recipe", "Prefix", craft);
            use();
            CraftHook("Recipe", "Postfix", craft[1], products.ToList());
            CraftHook("Recipe", "Finalizer", craft[1]);
            place();
            CraftHook("RecipeDelivery", "Postfix", delivery[0], new List<GameItem>());
            CraftHook("RecipeDelivery", "Postfix", delivery[0], new List<GameItem>());
            CraftHook("RecipeDelivery", "Finalizer", delivery[0]);
        }

        static void StackProducts()
        {
            var b = Start();
            var target = Paper(3, 9);
            var ink = Stock.Add("ink");
            Buy(target, 6);
            Buy(ink, 12);
            var product = Paper(2, owned: false);
            PlaceRecipe(ink, ink.Destroy, () => MergeStack(product, target), product, product);
            Economy.Audit(b);
            Check(b.Lots["pool/paper"].Qty == 5 && b.Lots["pool/paper"].Net == 18
                && b.Balance(A.Suspense) == 0 && b.Journal.Count(e => e.Kind == Kind.Finish) == 1,
                "full recipe merge preserves input cost once through audit");

            product = Paper(2, owned: false);
            PlaceRecipe(target, () => target.unitCount -= 2, () => MergeStack(product, target), product);
            Economy.Audit(b);
            Check(b.Lots["pool/paper"].Qty == 5 && b.Lots["pool/paper"].Net == 18
                && b.Journal.Last().Kind == Kind.Finish && b.Balance(A.Suspense) == 0,
                "same-key output cannot erase the consumption measured before placement");

            product = Paper(2, owned: false);
            PlaceRecipe(null, () => { }, () => { MergeStack(product, target); product.unitValue = 0; }, product);
            Check(b.Lots["pool/paper"].Qty == 7 && b.Lots["pool/paper"].Net == 26
                && b.Journal.Last().Kind == Kind.Base && b.Balance(A.Suspense) == -8,
                "unpriced merge estimates only new units at product BASE");

            b = Start();
            var chip = Printer();
            b.Gift("printer", Economy.Describe(Economy.Host(chip)));
            b.Gift("chip", Economy.Describe(chip));
            target = Paper(2, 9);
            Buy(target, 6);
            var feed = Economy.Host(chip).children.Add("feed");
            Buy(feed, 16);
            FeedPrinter(chip, feed.Destroy, feed);
            product = Paper(3, owned: false);
            var pen = Stock.Add("pen", 1, 4);
            FinishPrinter(chip, () =>
            {
                MergeStack(product, target, 2);
                product.MoveTo(Stock);
            }, product, pen);
            Economy.Audit(b);
            Check(b.Lots["pool/paper"].Qty == 5 && b.Lots["pool/paper"].Net == 18
                && b.Lots["pool/pen"].Net == 4 && b.Balance(A.Wip) == 0 && b.Balance(A.Suspense) == 0,
                "partial printer merge uses full product count and product BASE");

            feed = Economy.Host(chip).children.Add("feed");
            Buy(feed, 11);
            FeedPrinter(chip, feed.Destroy, feed);
            var first = Paper(1, owned: false);
            var second = Paper(2, owned: false);
            FinishPrinter(chip, () =>
            {
                first.MoveTo(Stock);
                MergeStack(second, target, 1);
                MergeStack(second, first);
            }, first, second);
            Economy.Audit(b);
            Check(b.Lots["pool/paper"].Qty == 8 && b.Lots["pool/paper"].Net == 29
                && b.Balance(A.Suspense) == 0, "one printer product split across old and new stacks");

            ink = Stock.Add("ink");
            Buy(ink, 7);
            product = Paper(1, owned: false);
            PlaceRecipe(ink, ink.Destroy, () => { product.Destroy(); target.unitCount++; }, product);
            Check(b.Balance(A.Suspense) == 7 && b.Lots["pool/paper"].Qty == 8,
                "unrelated increase cannot replace a lost product");
            target.unitCount--;
            ink = Stock.Add("ink");
            Buy(ink, 8);
            product = Paper(2, owned: false);
            PlaceRecipe(ink, ink.Destroy, () => { MergeStack(product, target); target.MoveTo(null); }, product);
            Check(b.Balance(A.Suspense) == 15 && b.Lots["pool/paper"].Qty == 8,
                "merged destination must remain owned at settlement");

            b = Start();
            target = Paper(2, 9);
            Buy(target, 6);
            product = Paper(2, owned: false);
            ink = Stock.Add("unrecorded");
            PlaceRecipe(ink, ink.Destroy, () => MergeStack(product, target), product);
            Check(b.Lots["pool/paper"].Qty == 4 && b.Lots["pool/paper"].Net == 14
                && b.Journal.Last().Kind == Kind.Base && b.Balance(A.Wip) == 0,
                "unrecorded consumed lot falls back to incoming BASE without stranded WIP");

            b = Start();
            target = Paper(2);
            Buy(target, 6);
            ink = Stock.Add("ink");
            Buy(ink, 8);
            product = Paper(2, owned: false);
            PlaceRecipe(ink, ink.Destroy, () =>
            {
                MergeStack(product, target);
                b.Start("other.start", "other", Economy.Describe(ink));
                b.Finish("other.finish", "other", new Part("pool/paper", "paper", 2, 4));
            }, product);
            Economy.Audit(b);
            Check(b.Lots["pool/paper"].Qty == 4 && b.Lots["pool/paper"].Net == 14
                && b.Journal.Count(e => e.Kind == Kind.Finish) == 1 && b.Balance(A.Suspense) == 0,
                "a nested production posting prevents duplicate merged delivery");
        }

        static void StackTrades()
        {
            var b = Start();
            var given = Stock.Add("gift");
            var target = Paper(3, 9);
            Buy(given, 12);
            Buy(target, 6);
            object[] barter = { null };
            CraftHook("Barter", "Prefix", barter);
            Client.isBusinessComplete = true;
            given.Destroy();
            MergeStack(Paper(2, owned: false), target);
            Stock.Add("pen", 1, 4);
            CraftHook("Barter", "Postfix", barter);
            CraftHook("Barter", "Postfix", barter);
            CraftHook("Barter", "Finalizer", barter);
            Economy.Audit(b);
            Check(b.Lots["pool/paper"].Qty == 5 && b.Lots["pool/paper"].Net == 14
                && b.Lots["pool/pen"].Net == 4 && b.Balance(A.Suspense) == 0 && b.Cash == 82,
                "barter prices the merged receipt by incoming BASE exactly once");

            Client.isBusinessComplete = false;
            Barter(() => { Client.isBusinessComplete = true; MergeStack(Paper(1, owned: false), target); });
            Check(b.Lots["pool/paper"].Qty == 6 && b.Lots["pool/paper"].Net == 14
                && b.Journal.Last().Kind == Kind.Gift, "merged free reward keeps zero cost");

            b = Start();
            target = Paper(3);
            Buy(target, 6);
            Barter(() =>
            {
                Client.isBusinessComplete = true;
                target.unitCount--;
                Stock.Add("new");
            }, false);
            Check(b.Lots["pool/paper"].Qty == 2 && b.Lots["pool/new"].Net == 2,
                "same-reference outgoing stack delta transfers only the units given");

            b = Start();
            target = Paper(3, 9);
            given = Stock.Add("old");
            Buy(target, 6);
            Buy(given, 16);
            Barter(() =>
            {
                Client.isBusinessComplete = true;
                given.Destroy();
                var incoming = Paper(3, owned: false);
                MergeStack(incoming, target, 2);
                incoming.MoveTo(Stock);
                Stock.Add("pen", 1, 4);
            }, false);
            Economy.Audit(b);
            Check(b.Lots["pool/paper"].Qty == 6 && b.Lots["pool/paper"].Net == 18
                && b.Lots["pool/pen"].Net == 4 && b.Balance(A.Suspense) == 0,
                "partial barter merge retains both the merged units and the remainder exactly once");

            b = Start();
            target = Paper(3);
            given = Stock.Add("old");
            Buy(target, 6);
            Buy(given, 9);
            Barter(() =>
            {
                Client.isBusinessComplete = true;
                given.Destroy();
                MergeStack(Paper(2, owned: false), target);
                target.unitCount--;
                Stock.Add("pen");
            }, false);
            Check(b.Journal.Last().Kind == Kind.Issue && !b.Lots.ContainsKey("pool/pen")
                && b.Lots["pool/old"].Net == 9, "inconsistent barter target cannot load all cost onto survivors");
        }

        static void ToolPackaging()
        {
            var b = Start();
            var tool = Stock.Add("tool");
            Buy(tool, 2);
            var loose = Stock.Add("wood", 1, 4);
            Buy(loose, 12);
            object[] start = { tool, loose, null };
            Call(typeof(MoreProduction), "ToolPack", "Prefix", start);
            loose.Destroy();
            var pack = tool.children.Add("wood_pack", 1, 4);
            pack.tags[MaterialCompactorHelper.COMPACTED_TAG] = 1;
            pack.tags["packed"] = 1;
            Call(typeof(MoreProduction), "ToolPack", "Postfix", start[2]);
            Call(typeof(MoreProduction), "ToolPack", "Postfix", start[2]);
            Economy.Audit(b);
            Check(!b.Lots.ContainsKey("pool/wood") && b.Lots["pool/wood_pack"].Net == 12
                && b.Journal.Count(e => e.Kind == Kind.Move) == 1 && b.Balance(A.Suspense) == 0,
                "direct tool targeting transfers one unit into a new pack");

            start[1] = loose = Stock.Add("wood", 1, 4);
            Buy(loose, 6);
            Call(typeof(MoreProduction), "ToolPack", "Prefix", start);
            object[] absorb = { tool, loose, null };
            Call(typeof(MoreProduction), "Absorb", "Prefix", absorb);
            loose.Destroy();
            pack.tags["packed"]++;
            Call(typeof(MoreProduction), "Absorb", "Postfix", true, absorb[2]);
            Call(typeof(MoreProduction), "ToolPack", "Postfix", start[2]);
            Check(b.Lots["pool/wood_pack"].Qty == 2 && b.Lots["pool/wood_pack"].Net == 18
                && b.Journal.Count(e => e.Kind == Kind.Move) == 2, "overlapping pack observers post once");

            object[] unpack = { pack, null };
            Call(typeof(MoreProduction), "Unpack", "Prefix", unpack);
            pack.tags["packed"]--;
            start[1] = loose = Stock.Add("wood", 1, 4);
            Call(typeof(MoreProduction), "Unpack", "Postfix", unpack[1]);
            Call(typeof(MoreProduction), "ToolPack", "Prefix", start);
            loose.Destroy();
            Stock.Add("wood", 1, 4);
            Call(typeof(MoreProduction), "ToolPack", "Postfix", start[2]);
            Economy.Audit(b);
            Check(b.Lots["pool/wood_pack"].Net == 9 && b.Lots["pool/wood"].Net == 9
                && b.Journal.Count(e => e.Kind == Kind.Move) == 3 && b.Balance(A.Suspense) == 0,
                "unpack carries average cost and a failed repack restores loose stock");
        }

        static void StackReceiptReplay()
        {
            StackProducts();
            StackTrades();
            ToolPackaging();
        }
    }
}
