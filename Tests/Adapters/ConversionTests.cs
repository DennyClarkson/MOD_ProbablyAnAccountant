using System;
using System.Linq;

namespace ProbablyAccountant
{
    partial class GameItem { internal string conversionTarget = ""; }
    static class MachineDesequencer
    {
        internal const string DESEQUENCER_TARGET_ID_TAG = "target";
        public static void FinishDesequencer() { }
    }
    static class ModuleHelper { public static void RestoreModule() { } }
    static class ToolDirectory { public static void DoScrewdriverJob() { } }
    static partial class AdapterTests
    {
        static void ConversionReplay()
        {
            object Begin(string patch, params object[] inputs)
            {
                var args = inputs.Concat(new object[] { null }).ToArray();
                Call(patch=="PackedStashRepair"?typeof(MoreProduction):typeof(Economy), patch, "Prefix", args);
                return args.Last();
            }
            void End(string patch, object state)
            {
                Call(patch=="PackedStashRepair"?typeof(MoreProduction):typeof(Economy), patch, "Postfix", state);
                Call(patch=="PackedStashRepair"?typeof(MoreProduction):typeof(Economy), patch, "Postfix", state);
                Call(patch=="PackedStashRepair"?typeof(MoreProduction):typeof(Economy), patch, "Finalizer", state);
            }
            GameItem Deliver(GameInventory grid, string id, int number, int price = 100, GameInventory spill = null)
            {
                var item = new GameItemElement { identifier = id, uniqueId = number, unitCount = 1, unitValue = price };
                if (id.EndsWith("_keycard")) item.tags["ACCESS_CARD"] = 1;
                else if (id.StartsWith("system_module_")) item.tags["MODULE_TAG"] = 1;
                else item.tags[TypeHelper.MATERIAL] = 1;
                Call(typeof(Economy), "StockDelivery", "Prefix", grid, item);
                item.MoveTo(spill ?? grid);
                return item;
            }
            foreach (string mode in new[] { "write", "rewrite", "free", "unpriced", "wrong", "special", "stale",
                "destroyed", "no receipt", "duplicate", "abort", "unknown", "old stock", "no consumption", "reset", "payment" })
            {
                var b = Start();
                var device = Stock.Add("desequencer", uniqueId: 11);
                device.machine = true;
                Buy(device, 24);
                device.conversionTarget = mode == "unknown" ? "mod_card" : "sec_keycard";
                var input = new GameSlotInventory { parent = device };
                var output = new GameSlotInventory { parent = device };
                var original = input.Add(mode == "rewrite" ? "med_keycard" : "blank_keycard", uniqueId: 12);
                original.tags["ACCESS_CARD"] = 1;
                if (mode == "special") original.tags["HACKED_KEYCARD_TAG"] = 1;
                EmporiumEntry.Instance.aliases.Add(original);
                if (mode == "free") b.Gift("free", Economy.Describe(original));
                else if (mode != "unpriced") Buy(original, 17);
                var existing = mode == "old stock" ? Stock.Add("sec_keycard", uniqueId: 13) : null;
                int start = b.Journal.Count;
                var state = Begin("WriteCard", device, input, output);
                if (mode == "abort")
                {
                    Call(typeof(Economy), "WriteCard", "Finalizer", state);
                    state = Begin("WriteCard", device, input, output);
                }
                if (mode == "stale") Reload(b);
                if (mode == "reset") Economy.Reset();
                if (mode == "payment") Store.playerCash--;
                GameItem made;
                if (existing != null)
                {
                    made = existing;
                    made.MoveTo(null);
                    Call(typeof(Economy), "StockDelivery", "Prefix", output, made);
                    made.MoveTo(Stock);
                }
                else if (mode == "no receipt") made = Stock.Add("sec_keycard", uniqueId: 13);
                else made = Deliver(output, mode == "wrong" ? "med_keycard" : "sec_keycard", 13,
                    spill: mode == "rewrite" ? Stock : null);
                if (mode == "duplicate") Deliver(output, "sec_keycard", 14, spill: Stock);
                if (mode == "destroyed") made.Destroy();
                if (mode != "no consumption" && mode != "special") original.Destroy();
                if (made.parentInventory == output) EmporiumEntry.Instance.aliases.Add(made);
                End("WriteCard", state);
                string key = Economy.Key(made);
                if (mode == "special" || mode == "unknown" || mode == "stale" || mode == "reset")
                    Check(b.Journal.Count == start && Main.Current.Journal.Count == start, "card excludes " + mode);
                else if (mode == "unpriced")
                    Check(b.Journal.Last().Kind == Kind.Base && b.Journal.Last().Missing && b.Lots[key].Net == 100 &&
                        b.Balance(A.Wip) == 0 && b.Balance(A.Suspense) == -100, "card without known input uses delivered BASE");
                else if (mode == "write" || mode == "rewrite" || mode == "free" || mode == "abort")
                {
                    Economy.Audit(b);
                    b = Reload(b);
                    Check(b.Journal.Count == start + 2 && b.Journal.Last().Id.StartsWith("card.write.finish#") &&
                        !b.Lots.ContainsKey(Economy.Key(original)) && b.Lots[key].Net == (mode == "free" ? 0 : 17) &&
                        b.Balance(A.Wip) == 0 && b.Balance(A.Suspense) == 0 && b.Cash == Store.playerCash &&
                        ProductionCard.Read(b.Journal.Last()).Inputs(b, start + 1)?.Count == 1, "card conversion " + mode);
                }
                else Check(b.Journal.Count == start + 1 && b.Journal.Last().Id.StartsWith("card.write.review#") &&
                    !b.Lots.ContainsKey(key) && b.Lots[Economy.Key(original)].Net == 17, "card review " + mode);
            }

            foreach (string mode in new[] { "loose", "pack", "last", "retained", "invalid", "wrong count", "extra removal",
                "partial cost", "missing proxy" })
            {
                var b = Start();
                var damaged = Stock.Add("system_module_corrupt", uniqueId: 1);
                damaged.tags["MODULE_TAG"] = 1;
                Buy(damaged, 15);
                bool packed = mode == "pack" || mode == "last" || mode == "wrong count" || mode == "missing proxy";
                var material = Stock.Add(packed ? "common_electronic_tray" : "common_electronic", uniqueId: 2);
                material.tags[TypeHelper.MATERIAL] = 1;
                if (packed)
                {
                    material.tags[MaterialCompactorHelper.COMPACTED_TAG] = 1;
                    material.tags[MaterialCompactorHelper.COMPACTED_COUNT_INT] = mode == "last" ? 1 : 3;
                }
                if (mode != "partial cost") Buy(material, 9);
                GameItem extra = null;
                if (mode == "extra removal")
                {
                    extra = Stock.Add("common_electronic", uniqueId: 4);
                    extra.tags[TypeHelper.MATERIAL] = 1;
                    Buy(extra, 4);
                }
                object tray = packed ? Begin("PackedStashRepair", material, damaged) : null;
                var loose = packed ? new GameItemElement { identifier = "common_electronic", unitCount = 1 } : material;
                var state = mode == "missing proxy" ? null : Begin("RestoreModule", damaged, loose);
                if (mode != "retained") loose.Destroy();
                damaged.Destroy();
                extra?.Destroy();
                var made = Deliver(Stock, mode == "invalid" ? "system_module_modded" :
                    mode == "pack" ? "system_module_efficiancy" : mode == "last" ? "system_module_quality" :
                    "system_module_performance", 3);
                End("RestoreModule", state);
                if (packed)
                {
                    if (mode == "last") material.Destroy();
                    else material.tags[MaterialCompactorHelper.COMPACTED_COUNT_INT] -= mode == "wrong count" ? 2 : 1;
                    End("PackedStashRepair", tray);
                }
                if (mode == "partial cost")
                    Check(b.Lots[Economy.Key(made)].Net == 15 && b.Lots[Economy.Key(made)].Missing &&
                        b.Journal.Last().Missing && b.Balance(A.Wip) == 0, "module partial input cost remains flagged");
                else if (mode == "pack" || mode == "last" || mode == "loose")
                {
                    int n = b.Journal.Count;
                    Economy.Audit(b);
                    Check(b.Journal.Count == n && b.Journal.Last().Id.StartsWith("module.restore.finish#") &&
                        b.Lots[Economy.Key(made)].Net == (mode == "pack" ? 18 : 24) && b.Balance(A.Suspense) == 0 &&
                        b.Balance(A.Raw) == (mode == "pack" ? 6 : 0) && b.Balance(A.Wip) == 0, "module conversion " + mode);
                }
                else Check(b.Journal.Last().Id.StartsWith("module.restore.review#") && b.Lots[Economy.Key(damaged)].Net == 15 &&
                    !b.Lots.ContainsKey(Economy.Key(made)), "module review " + mode);
            }

            foreach (string mode in new[] { "complete", "partial", "unexpected", "missing input", "free" })
            {
                var b = Start();
                var tool = Stock.Add("parts_organizer", uniqueId: 1);
                Buy(tool, 7);
                var ruined = Stock.Add("system_module_ruined", uniqueId: 2);
                ruined.tags["MODULE_TAG"] = 1;
                if (mode == "free") b.Gift("gift", Economy.Describe(ruined));
                else if (mode != "missing input") Buy(ruined, 16);
                var state = Begin("StripModule", tool, ruined);
                ruined.Destroy();
                Deliver(Stock, "common_electronic", 3, 33);
                Deliver(Stock, "printer_plastic", 4, 12);
                if (mode != "partial") Deliver(Stock, mode == "unexpected" ? "wood" : "junk", 5, 3);
                End("StripModule", state);
                if (mode == "partial" || mode == "unexpected")
                    Check(b.Journal.Last().Id.StartsWith("module.strip.review#") && b.Balance(A.Raw) == 0 &&
                        b.Lots[Economy.Key(ruined)].Net == 16, "module disassembly rejected " + mode);
                else
                {
                    int n = b.Journal.Count;
                    Economy.Audit(b);
                    b = Reload(b);
                    Check(b.Journal.Count == n && b.Journal.Last().Id.StartsWith("module.strip.finish#") &&
                        b.Lots[Economy.Key(tool)].Net == 7 && !b.Lots.ContainsKey(Economy.Key(ruined)) &&
                        b.Balance(A.Wip) == 0 && b.Balance(A.Raw) == (mode == "missing input" ? 48 : mode == "free" ? 0 : 16) &&
                        b.Balance(A.Suspense) == (mode == "missing input" ? -48 : 0), "module disassembly " + mode);
                }
            }
        }
    }
}
