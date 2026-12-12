using System.Linq;

namespace ProbablyAccountant
{
    static partial class WaterHelper { internal const string LIQUID_CONTAINER_CAPACITY = "capacity"; }
    static class IngotPurityHelper { internal const string INGOT_PURITY_TAG = "ingotMl"; }
    static class WaterTankHelper
    {
        internal const string IDENTIFIER = "water_tank";
        internal const int START_ML = 20000, MAX_ML = 50000, SCRAP_ML = 2000, INGOT_ML_DEFAULT = 6000;
        internal static bool IsTank(GameItem item) => item.IsTag("tank");
        internal static int GetIngotMl(GameItem item) => item.tags[IngotPurityHelper.INGOT_PURITY_TAG];
    }

    static partial class AdapterTests
    {
        static void TankReplay()
        {
            const string cap = WaterHelper.LIQUID_CONTAINER_CAPACITY;
            GameItem Tank(int ml, bool filled = false)
            {
                var tank = Stock.Add("water_tank", uniqueId: 13, value: filled ? 10 : 0);
                tank.tags["tank"] = tank.tags[WaterHelper.LIQUID_CONTAINER_TAG] = 1;
                tank.tags[cap] = ml * 1000;
                tank.containerPrice = 30;
                tank.volume = filled ? 1000000 : 0;
                Buy(tank, filled ? 40 : 30);
                return tank;
            }
            var b = Start();
            var target = Tank(20000, true);
            var key = Economy.Key(target);
            var scrap = UpgradePart("scrap_metal");
            ImproveTarget(scrap, target, () => {
                target.tags[cap] += 2000000;
                target.unitValue += scrap.unitValue;
                scrap.Destroy();
            });
            Check(b.Lots[key].Net == 47 && b.Lots[key].Shell?.Net == 37 && b.Lots[key].Estimated
                && b.Balance(A.Raw) == 0 && b.Cash == 53, "tank upgrade splits a legacy full lot at its pre-upgrade price");
            Economy.Audit(b);
            b.Close(1, 53);
            b = Reload(b);
            var ingot = UpgradePart("metal_ingot", 9);
            ingot.tags[IngotPurityHelper.INGOT_PURITY_TAG] = 14000;
            ImproveTarget(ingot, target, () => { target.tags[cap] += 14000000; ingot.Destroy(); });
            Check(b.Lots[key].Net == 56 && b.Lots[key].Shell?.Net == 46 && b.Journal.Last().Day == 2,
                "ingot purity determines gain while the paid cost follows the tank across days");
            ImproveTarget(target, new GameItem { identifier = "drain" }, () => target.volume = 0);
            Check(b.Lots[key].Net == 46 && b.Balance(A.Loss) == 10 && b.Cash == 44,
                "tank drain releases only liquid after two upgrades and reload");

            b = Start();
            target = Tank(49000);
            ingot = UpgradePart("metal_ingot");
            ImproveTarget(ingot, target, () => { target.tags[cap] = 50000000; ingot.Destroy(); });
            Check(b.Lots[key].Net == 37 && b.Lots[key].Shell?.Net == 37, "last litre still uses an entire ingot");
            scrap = UpgradePart("scrap_metal");
            int entries = b.Journal.Count;
            ImproveTarget(scrap, target, () => { });
            Check(b.Journal.Count == entries && b.Balance(A.Raw) == 7, "full tank rejects a further upgrade");
            target.tags[cap] = 20000000;
            ImproveTarget(scrap, target, () => { target.tags[cap] += 2000000; });
            Check(b.Journal.Count == entries && b.Balance(A.Raw) == 7, "Tinkerer kept loose tank material");
            ImproveTarget(scrap, target, () => { target.tags[cap] += 2000000; target.volume++; scrap.Destroy(); });
            Check(b.Journal.Last().Kind == Kind.Issue && b.Lots[key].Net == 37, "changed contents block tank improvement");

            b = Start();
            target = Tank(20000);
            var pack = Stock.Add("compacted_scrap_metal");
            pack.tags[TypeHelper.MATERIAL] = pack.tags[MaterialCompactorHelper.COMPACTED_TAG] = 1;
            pack.tags["packed"] = 2;
            Buy(pack, 12);
            ImproveTarget(pack, target, () => { target.tags[cap] += 2000000; pack.tags["packed"]--; });
            Check(b.Lots[key].Net == 36 && b.Balance(A.Raw) == 6, "tank consumes one packed scrap");
            var fridge = Stock.Add("fridge", uniqueId: 22);
            fridge.tags[MachineFridge.FRIDGE_TAG] = 1;
            fridge.machine = true;
            Buy(fridge, 10);
            scrap = UpgradePart("scrap_metal");
            ImproveTarget(pack, fridge, () => {
                var proxy = new GameItemElement { identifier = "scrap_metal", unitCount = 1, ownedWhenDetached = true };
                proxy.tags[TypeHelper.MATERIAL] = 1;
                ImproveTarget(proxy, fridge, () => {
                    object[] args = { proxy, null };
                    Call(typeof(ExtraEconomy), "MachineFridgeUpgradeStorage", "Prefix", args);
                    fridge.tags[MachineFridge.FRIDGE_STORAGE_UPGRADE_COUNT_TAG] = 1;
                    proxy.Destroy();
                    Call(typeof(ExtraEconomy), "MachineFridgeUpgradeStorage", "Postfix", fridge, args[1]);
                });
                pack.Destroy();
            });
            Economy.Audit(b);
            Check(b.Balance(A.Equipment) == 16 && b.Balance(A.Raw) == 7 && b.Lots[Economy.Key(scrap)].Qty == 1
                && !b.Journal.Any(e => e.Missing), "nested equipment helper skips proxy and costs last packed unit once");

            object[] old = { scrap, null };
            Call(typeof(ExtraEconomy), "MachineFridgeUpgradeStorage", "Prefix", old);
            b.Close(1, b.Cash);
            scrap.Destroy();
            Call(typeof(ExtraEconomy), "MachineFridgeUpgradeStorage", "Postfix", fridge, old[1]);
            Call(typeof(ExtraEconomy), "MachineFridgeUpgradeStorage", "Postfix", fridge, old[1]);
            Check(b.Journal.Count(e => e.Kind == Kind.Issue) == 1 && b.Balance(A.Equipment) == 16,
                "stale equipment callback across a close is reviewed once");

            b = Start();
            Client.identifier = "landlordVending";
            var vendor = UnlockDevice(false);
            var core = vendor.children.childItems.Single();
            var tray = Stock.Add("common_electronic_tray");
            tray.tags[TypeHelper.MATERIAL] = tray.tags[MaterialCompactorHelper.COMPACTED_TAG] = tray.tags["packed"] = 1;
            Buy(tray, 11);
            vendor.tags[VendingMachineHelper.VENDING_ATTRACTIVENESS] = 15;
            ImproveTarget(tray, core, () => { vendor.tags[VendingMachineHelper.VENDING_ATTRACTIVENESS] += 5; tray.Destroy(); });
            Check(b.Lots[Economy.Key(vendor)].Net == 11 && b.Balance(A.Raw) == 0,
                "packed electronics improve vending host rather than core");

            void PackedPower(string tag, string counter)
            {
                var book = Start();
                var machine = Stock.Add(tag, uniqueId: 77);
                machine.machine = true;
                machine.tags[tag] = 1;
                Buy(machine, 8);
                var electronics = Stock.Add("common_electronic_tray");
                electronics.tags[TypeHelper.MATERIAL] = electronics.tags[MaterialCompactorHelper.COMPACTED_TAG] = 1;
                electronics.tags["packed"] = 2;
                Buy(electronics, 10);
                ImproveTarget(electronics, machine, () => { machine.tags[counter] = 1; electronics.tags["packed"]--; });
                Check(book.Balance(A.Equipment) == 13 && book.Balance(A.Raw) == 5, "packed electronics for " + tag);
            }
            PackedPower(MachineFridge.FRIDGE_TAG, MachineFridge.FRIDGE_POWER_UPGRADE_COUNT_TAG);
            PackedPower(MachineRAS.RAS_TAG, MachineRAS.RAS_POWER_UPGRADE_COUNT_TAG);
            PackedPower(ReactorHelper.REACTOR_TAG, ReactorUpgradeGraph.POINTS_INT);

            void Goods(string name, string material, string tag, int before, int after)
            {
                var book = Start();
                var item = Stock.Add(name, uniqueId: 1);
                if (name == "animal_cage") item.tags[AnimalCage.CAGE_TAG] = 1;
                if (before != 0) item.tags[tag] = before;
                Buy(item, 20);
                var part = UpgradePart(material);
                ImproveTarget(part, item, () => { item.tags[tag] = after; part.Destroy(); });
                Economy.Audit(book);
                Check(book.Lots[Economy.Key(item)].Net == 27 && book.Balance(A.Raw) == 0 &&
                    book.Balance(A.Goods) == 27 && book.Journal.Last().Kind == Kind.Move, name + " upgrade follows goods classification");
            }
            Goods("animal_cage", "metal_ingot", AnimalCage.CAGE_SIZE_TAG, 7, 8);
            Goods("bottle_printer", "common_electronic", MachineBottlePrinter.PRINTER_UPGRADE_COUNT_TAG, 8, 9);
            Goods("vacuum_robot", "common_electronic", HusbandryHelper.VACUUM_INCINERATOR_UPGRADED_TAG, 0, 0);
        }
    }
}
