using System;
using System.Linq;

namespace ProbablyAccountant
{
    static class RepackagerHelper
    {
        internal const int MAX_UPGRADES = 4;
        internal const string POWER_UPGRADE_COUNT_INT = "powerLevel", HEAT_UPGRADE_COUNT_INT = "heatLevel";
        internal static bool IsRepackager(GameItem item) => item.identifier == "repackager";
    }

    static class ToolboxHelper
    {
        internal const int TOOLBOX_START_SLOTS = 3, TOOLBOX_MAX_SLOTS = 9;
        internal const string TOOLBOX_UNLOCKED_SLOTS_INT = "slots", TOOLBOX_TAG = "box";
    }

    static class StorageExpansionHelper
    {
        internal const int MAX_TABS = 5;
        internal const string STORAGE_EXPANSION_TABS_INT = "tabs";
    }

    static partial class AdapterTests
    {
        static void ImproveTarget(GameItem item, GameItem target, Action action)
        {
            object[] args = { item, target, null };
            Call(typeof(Fermentation), "Drain", "Prefix", args);
            action();
            Call(typeof(Fermentation), "Drain", "Postfix", args);
            Call(typeof(Fermentation), "Drain", "Postfix", args);
        }

        static GameItem UpgradePart(string type, int price = 7)
        {
            var item = Stock.Add(type, value: 150, uniqueId: 42);
            if (!type.EndsWith("_kit")) item.tags[TypeHelper.MATERIAL] = 1;
            if (price == 0) Main.Current.Gift("gift", Economy.Describe(item));
            else Buy(item, price);
            return item;
        }

        static void ImprovementReplay()
        {
            TankReplay();
            const string converter = CurrentConverterHelper.CURRENT_CONVERTER_UPGRADE_COUNT_INT;
            const string battery = HypertechBatteryHelper.HYPERTECH_BATTERY_UPGRADE_COUNT_INT;
            const string output = HypertechBatteryHelper.HYPERTECH_BATTERY_OUTPUT_INT;
            const string module = MachineHelper.MODULE_UPGRADE_STAGE_INT;
            const string tabs = StorageExpansionHelper.STORAGE_EXPANSION_TABS_INT;
            const string kit = "storage_bay_expansion_kit";
            const string electronic = "common_electronic";
            void Case(string name, string type, string tag, int before, int after, int cost = 7)
            {
                var book = Start();
                var target = Stock.Add(name, 1, 300, 13);
                target.tags[tag] = before;
                if (tag == module) { target.machine = true; target.tags[MachineHelper.STANDARD_MACHINE_TAG] = 1; }
                if (tag == battery) target.tags[output] = 12;
                if (tag == converter || tag == battery)
                {
                    target.tags[PowerHelper.POWER_SOURCE_ITEM_TAG] = 1;
                    target.charge = 30;
                }
                if (name == "toolbox") target.tags[ToolboxHelper.TOOLBOX_TAG] = 1;
                Buy(target, 40);
                var child = target.children.Add("content", 1, 800, 14);
                Buy(child, 6);
                var material = UpgradePart(type, cost);
                int count = book.Journal.Count;
                ImproveTarget(material, target, () => {
                    target.tags[tag] = after;
                    if (tag == battery) target.tags[output] += 10;
                    target.unitValue += 100;
                    material.Destroy();
                    if (type == electronic)
                    {
                        // Later upgrade helpers still see the same destroyed argument.
                        material.ownedWhenDetached = true;
                        object[] args = { material, null };
                        Call(typeof(ExtraEconomy), "ReactorHelperUpgrade", "Prefix", args);
                        Call(typeof(ExtraEconomy), "ReactorHelperUpgrade", "Postfix", target, args[1]);
                    }
                });
                Economy.Audit(book);
                var entry = book.Journal.Last();
                var body = book.Lots[Economy.Key(target)];
                Check(book.Journal.Count == count + 1 && entry.Kind == Kind.Move && !entry.Missing
                    && body.Qty == 1 && body.Cost == 40 + cost && book.Lots.Count == 2
                    && book.Lots[Economy.Key(child)].Net == 6 && book.Cash == 54 - cost
                    && book.Balance(A.Depreciation) == 0 && book.Balance(A.Accum) == 0
                    && (tag == module ? book.Balance(A.Equipment) == 40 + cost :
                        tag == tabs ? entry.InternalCost == cost && entry.Lines.Count == 0 :
                        book.Balance(A.Goods) == 46 + cost && book.Balance(A.Raw) == 0),
                    "upgrade keeps one " + name + " body and untouched contents, " + tag + " via " + type);
            }
            Case("current_converter", electronic, converter, 4, 5);
            Case("toolbox", "scrap_metal", ToolboxHelper.TOOLBOX_UNLOCKED_SLOTS_INT, 3, 4);
            Case("storage_bay", kit, tabs, 0, 2);
            Case("storage_bay_large", kit, tabs, 2, 3, 0);
            Case("storage_bay_chem", kit, tabs, 3, 4);
            Case("printer", "module_bay_expansion_kit", module, 1, 2);
            Case("metal_scanner", electronic, ScavHelper.SCAV_SCANNER_DOUBLE_CHANCE, 98, 100);
            Case("repackager", "scrap_metal", RepackagerHelper.HEAT_UPGRADE_COUNT_INT, 0, 1);
            Case("repackager", electronic, RepackagerHelper.POWER_UPGRADE_COUNT_INT, 3, 4);
            Case("energy_credit_hyp", "hypertech_electronic", battery, 0, 1);

            var b = Start();
            var tool = Stock.Add("current_converter", 1, 100, 4);
            Buy(tool, 40);
            var spare = UpgradePart(electronic, 11);
            var tray = Stock.Add("common_electronic_tray");
            tray.tags[TypeHelper.MATERIAL] = tray.tags[MaterialCompactorHelper.COMPACTED_TAG] = 1;
            tray.tags["packed"] = 2;
            Buy(tray, 20);
            string key = Economy.Key(tool), pack = Economy.Key(tray);
            b.Nrv[key] = 35;
            b.Nrv[pack] = 12;
            b.Nrv[Economy.Key(spare)] = 11;
            b.Close(1, 29, true);
            void Packed(bool retained)
            {
                ImproveTarget(tray, tool, () => {
                    var proxy = new GameItemElement { identifier = electronic, unitCount = 1, ownedWhenDetached = true };
                    proxy.tags[TypeHelper.MATERIAL] = 1;
                    ImproveTarget(proxy, tool, () => {
                        tool.tags[converter] = 1 + tool.ReadTagInt(converter);
                        if (!retained) proxy.Destroy();
                    });
                    if (retained) proxy.Destroy();
                    else if (tray.tags["packed"] == 1) tray.Destroy();
                    else tray.tags["packed"]--;
                });
            }
            int prior = b.Journal.Count;
            Packed(true);
            Check(b.Journal.Count == prior && b.Lots[pack].Qty == 2, "packed Tinkerer proxy disappears without a charge");
            Packed(false);
            Check(b.Journal.Count == prior + 1 && b.Lots[pack].Qty == 1 && b.Lots[pack].Reserve == 4
                && b.Lots[key].Cost == 46 && b.Lots[key].Reserve == 5 && b.Lots[key].Estimated,
                "one packed unit transfers net basis and preserves both reserves");
            Packed(false);
            Economy.Audit(b);
            b = Reload(b);
            Check(b.Journal.Count == prior + 2 && !b.Lots.ContainsKey(pack) && b.Lots[key].Net == 47
                && b.Lots[Economy.Key(spare)].Net == 11, "last packed unit and same-day upgrades survive reload");
            b.Sell("sale", 75, Economy.Describe(tool));
            Check(b.Balance(A.Cost) == 47 && b.Cash == 104, "sale releases upgraded net cost after reload");

            void Reject(string why, Action<GameItem,GameItem> edit, bool issue = true)
            {
                var book = Start();
                var target = Stock.Add("current_converter", uniqueId: 13);
                Buy(target, 40);
                var item = UpgradePart(electronic);
                string original = Economy.Key(target);
                int count = book.Journal.Count;
                ImproveTarget(item, target, () => edit(item, target));
                Check(book.Journal.Count == count + (issue ? 1 : 0) && (!issue || book.Journal.Last().Kind == Kind.Issue)
                    && book.Lots[original].Net == 40 && book.Balance(A.Raw) == 7 && book.Cash == 53, why);
            }
            Reject("cancelled targeting", (i,t) => { }, false);
            Reject("Tinkerer kept loose material", (i,t) => t.tags[converter] = 1, false);
            Reject("missing level gain", (i,t) => i.Destroy());
            Reject("unexpected level gain", (i,t) => { t.tags[converter] = 2; i.Destroy(); });
            Reject("changed target ID", (i,t) => { t.tags[converter] = 1; t.uniqueId++; i.Destroy(); });
            Reject("changed material ID in a pool", (i,t) => { t.tags[converter] = 1; i.uniqueId++; i.Destroy(); });
            Reject("duplicate physical target ID", (i,t) => {
                t.tags[converter] = 1; Stock.Add("current_converter", uniqueId: t.uniqueId); i.Destroy();
            });
            Reject("foreign parent after upgrade", (i,t) => { t.tags[converter] = 1; t.MoveTo(Stock.Add("foreign").children); i.Destroy(); });
            Reject("detached but not destroyed", (i,t) => { t.tags[converter] = 1; i.MoveTo(null); });
            Reject("replaced material", (i,t) => {
                t.tags[converter] = 1; i.Destroy(); Stock.Add(electronic).tags[TypeHelper.MATERIAL] = 1;
            });
            Reject("stale callback after reload", (i,t) => { Reload(Main.Current); t.tags[converter] = 1; i.Destroy(); }, false);
            Check(Main.Current.Journal.Count == 3 && Main.Current.Balance(A.Raw) == 7, "new book ignores stale callback");

            b = Start();
            tool = Stock.Add("current_converter");
            Buy(tool, 20);
            var loose = UpgradePart(electronic);
            ImproveTarget(loose, tool, () => { tool.tags[converter] = 1; loose.Destroy(); });
            Check(b.Journal.Last().Kind == Kind.Issue && b.Lots[Economy.Key(tool)].Net == 20
                && b.Balance(A.Raw) == 7, "pooled tool is never selected for capitalization");

            b = Start();
            tool = Stock.Add("current_converter", uniqueId: 13);
            Buy(tool, 20);
            loose = Stock.Add(electronic);
            loose.tags[TypeHelper.MATERIAL] = 1;
            b.Import(Economy.Describe(loose), null);
            ImproveTarget(loose, tool, () => { tool.tags[converter] = 1; loose.Destroy(); });
            Check(b.Journal.Last().Missing && b.Lots[Economy.Key(tool)].Missing && b.Lots.Count == 1
                && b.Lots[Economy.Key(tool)].Net == 20, "unknown material basis follows tool without inventing a price");

            b = Start();
            tool = Stock.Add("current_converter", uniqueId: 13);
            Buy(tool, 20);
            loose = UpgradePart(electronic);
            ImproveTarget(loose, tool, () => {
                tool.tags[converter] = 1;
                b.Use("other.observer", Economy.Describe(loose), A.Expense);
                loose.Destroy();
            });
            Check(b.Journal.Last().Kind == Kind.Issue && b.Lots[Economy.Key(tool)].Net == 20
                && b.Balance(A.Expense) == 7 && !b.Journal.Any(e => e.Kind == Kind.Move),
                "nested observer cannot capitalize the same part twice");
        }
    }
}
