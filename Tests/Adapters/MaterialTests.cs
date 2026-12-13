using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static GameItem MetalStock(GameInventory slot, string id, int value, int count = 0)
        {
            var item = slot.Add(id, 1, value);
            item.tags[TypeHelper.MATERIAL] = 1;
            if (count > 0)
            {
                item.tags[MaterialCompactorHelper.COMPACTED_TAG] = 1;
                item.tags[MaterialCompactorHelper.COMPACTED_COUNT_INT] = count;
            }
            return item;
        }

        static void OpenMetalPack(GameItem pack)
        {
            object[] args = { pack, null };
            Call(typeof(MoreProduction), "Unpack", "Prefix", args);
            int n = MaterialCompactorHelper.GetCount(pack);
            int share = pack.unitValue / n;
            MetalStock(Stock, "scrap_metal", share);
            if (n == 1) pack.Destroy();
            else
            {
                pack.tags[MaterialCompactorHelper.COMPACTED_COUNT_INT]--;
                pack.unitValue -= share;
            }
            Call(typeof(MoreProduction), "Unpack", "Postfix", args[1]);
            Call(typeof(MoreProduction), "Unpack", "Postfix", args[1]);
        }

        static void FurnaceSpill(bool junk, bool lost)
        {
            var b = Start();
            var furnace = Stock.Add("furnace");
            var source = furnace.children.Add("free");
            b.Gift("furnace", Economy.Describe(furnace));
            b.Gift("source", Economy.Describe(source));
            string input = junk ? "compacted_junk" : "compacted_scrap_metal";
            string product = junk ? "scrap_metal" : "metal_ingot";
            var pack = MetalStock(furnace.children, input, 80, junk ? 6 : 3);
            Buy(pack, 24);
            MoreProduction.FurnacePowered(source);
            pack.Destroy();
            for (int i = 0; i < (junk ? 4 : 2); i++)
            {
                var item = new GameItemElement { identifier = product, unitValue = 35, unitCount = 1 };
                item.tags[TypeHelper.MATERIAL] = 1;
                Call(typeof(Economy), "StockDelivery", "Prefix", furnace.children, item);
                if (i == 0) item.MoveTo(furnace.children);
                else if (!lost) item.MoveTo(Stock);
                else
                {
                    item.Destroy();
                    MetalStock(Stock, product, 35);
                }
            }
            MoreProduction.FurnaceComplete(furnace);
            MoreProduction.FurnaceComplete(furnace);
            if (lost)
                Check(b.Lots["pool/" + input].Net == 24 && !b.Lots.ContainsKey("pool/" + product),
                    "unrelated metal cannot replace a failed furnace delivery");
            else
            {
                Economy.Audit(b);
                var lot = b.Lots["pool/" + product];
                Check(!b.Lots.ContainsKey("pool/" + input) && lot.Net == 24 && lot.Qty == (junk ? 4 : 2)
                    && b.Journal.Last().Kind == Kind.Finish && b.Balance(A.Wip) == 0 && b.Balance(A.Suspense) == 0,
                    "furnace counts actual overflow once for " + product);
            }
        }

        static void MaterialReplay()
        {
            var b = Start();
            var tool = Stock.Add("scrap_compactor");
            b.Gift("tool", Economy.Describe(tool));
            var loose = MetalStock(Stock, "scrap_metal", 9);
            Buy(loose, 5);
            object[] action = { tool, loose, null };
            Call(typeof(MoreProduction), "ToolPack", "Prefix", action);
            loose.Destroy();
            var pack = MetalStock(tool.children, "compacted_scrap_metal", 9, 1);
            Call(typeof(MoreProduction), "ToolPack", "Postfix", action[2]);
            loose = MetalStock(Stock, "scrap_metal", 8);
            Buy(loose, 4);
            action = new object[] { loose, pack, null };
            Call(typeof(MoreProduction), "Pack", "Prefix", action);
            loose.Destroy();
            pack.tags[MaterialCompactorHelper.COMPACTED_COUNT_INT]++;
            pack.unitValue += 8;
            Call(typeof(MoreProduction), "Pack", "Postfix", action[2]);
            Check(b.Lots["pool/compacted_scrap_metal"].Net == 9 && !b.Lots.ContainsKey("pool/scrap_metal"),
                "new and topped-up scrap packs retain paid cost independently of displayed value");
            OpenMetalPack(pack);
            OpenMetalPack(pack);
            Economy.Audit(b);
            b = Reload(b);
            Check(b.Lots["pool/scrap_metal"].Qty == 2 && b.Lots["pool/scrap_metal"].Net == 9
                && b.Journal.Count(e => e.Kind == Kind.Move) == 4 && b.Balance(A.Suspense) == 0
                && b.Journal.Last().Kind == Kind.Move && !b.Journal.Any(e => e.Missing),
                "unpack integer shares including exhausted pack, duplicate callbacks, audit and reload");

            b = Start();
            pack = MetalStock(Stock, "compacted_scrap_metal", 10, 1);
            Buy(pack, 2);
            pack.tags[MaterialCompactorHelper.COMPACTED_COUNT_INT] = 3;
            pack.unitValue = 30;
            OpenMetalPack(pack);
            Economy.Audit(b);
            Check(b.Lots["pool/scrap_metal"].Net == 7.33m && b.Lots["pool/compacted_scrap_metal"].Net == 14.67m
                && b.Balance(A.Suspense) == -20 && b.Journal.Count(e => e.Id.StartsWith("material.basis#")) == 1
                && b.Journal.Last().Kind == Kind.Move && b.Journal.Last().Estimated,
                "unpack estimates only missing units of an observed pack and keeps the known purchase");

            b = Start();
            pack = MetalStock(Stock, "compacted_scrap_metal", 0, 1);
            b.Gift("free", Economy.Describe(pack));
            OpenMetalPack(pack);
            Check(!b.Journal.Last().Missing && !b.Journal.Last().Estimated && !b.Journal.Any(e => e.Kind == Kind.Base),
                "known free pack remains free");
            b = Start();
            pack = MetalStock(Stock, "compacted_scrap_metal", 0, 1);
            OpenMetalPack(pack);
            Check(b.Lots["pool/scrap_metal"].Missing && b.Journal.Last().Missing && b.Balance(A.Suspense) == 0,
                "unpriced detached unit retains its unknown basis");

            b = Start();
            loose = MetalStock(Stock, "scrap_metal", 9);
            pack = MetalStock(Stock, "compacted_scrap_metal", 11, 1);
            Buy(pack, 3);
            action = new object[] { loose, pack, null };
            Call(typeof(MoreProduction), "Pack", "Prefix", action);
            loose.Destroy();
            pack.tags[MaterialCompactorHelper.COMPACTED_COUNT_INT]++;
            pack.unitValue += 9;
            Call(typeof(MoreProduction), "Pack", "Postfix", action[2]);
            Call(typeof(MoreProduction), "Pack", "Postfix", action[2]);
            Economy.Audit(b);
            Check(b.Lots["pool/compacted_scrap_metal"].Net == 12 && b.Balance(A.Suspense) == -9
                && b.Journal.Single(e => e.Kind == Kind.Base).Id.StartsWith("material.basis#")
                && b.Journal.Last().Kind == Kind.Move && b.Cash == 97,
                "unrecorded loose input uses its own BASE once, never a blended pack value");

            b = Start();
            pack = MetalStock(Stock, "compacted_scrap_metal", 12, 1);
            b.Adjust("unknown", Economy.Describe(pack), 5);
            OpenMetalPack(pack);
            Check(b.Journal.Last().Kind == Kind.Move && b.Journal.Last().Missing && !b.Journal.Any(e => e.Kind == Kind.Base)
                && b.Lots["pool/scrap_metal"].Net == 5 && b.Balance(A.Suspense) == -5,
                "unpack keeps an unresolved original posting without creating a second estimate");

            b = Start();
            loose = MetalStock(Stock, "scrap_metal", 9);
            pack = MetalStock(Stock, "compacted_scrap_metal", 11, 1);
            action = new object[] { loose, pack, null };
            Call(typeof(MoreProduction), "Pack", "Prefix", action);
            loose.Destroy();
            pack.tags[MaterialCompactorHelper.COMPACTED_COUNT_INT]++;
            pack.unitValue += 7;
            Call(typeof(MoreProduction), "Pack", "Postfix", action[2]);
            Check(b.Journal.Last().Kind == Kind.Opening && b.Lots.Count == 0,
                "mismatched material value cannot create a transfer or estimated basis");
            FurnaceSpill(false, false);
            FurnaceSpill(true, false);
            FurnaceSpill(false, true);
        }
    }
}
