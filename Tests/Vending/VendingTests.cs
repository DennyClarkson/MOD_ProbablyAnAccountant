using System;
using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        // Synthetic state transitions. The actual observers select the journal entries.
        static GameItem Install(bool fountain, bool addCore = true)
        {
            var shop = EmporiumEntry.Instance;
            var slot = fountain ? shop.vendingFountainElement : shop.vendingMachineElement;
            var body = slot.Add(fountain ? "vending_fountain" : "vending_machine", uniqueId: fountain ? 12 : 11);
            body.machine = true;
            body.till = 0;
            if (addCore) body.children.Add(body.identifier + "_core");
            if (fountain) Store.isVendingFountainUnlocked = true;
            else Store.isVendingMachineUnlocked = true;
            return body;
        }

        static GameItem UnlockDevice(bool fountain, bool addCore = true)
        {
            string patch = fountain ? "LeasedFountain" : "LeasedMachine";
            object[] args = fountain ? new object[] { null } : new object[] { 0, null };
            Call(typeof(VendingLease), patch, "Prefix", args);
            var body = Install(fountain, addCore);
            Call(typeof(VendingLease), patch, "Postfix", args.Last());
            return body;
        }

        static void NetworkOrder(string id, int cash, Action deliver, string patch = "Wild",
            int? reported = null, bool wrongUpgrade = false, bool repeat = false, Action afterUnlock = null)
        {
            var upgrade = Store.networkUpgrade[id] = new NetworkUpgrade { id = id };
            object[] args = { null };
            Call(typeof(VendingLease), patch, "Prefix", args);
            try
            {
                Store.playerCash -= cash;
                Call(typeof(Economy), "Network", "Postfix", reported ?? cash);
                var target = wrongUpgrade ? new NetworkUpgrade { id = id } : upgrade;
                Call(typeof(VendingLease), "Identify", "Prefix", target);
                target.unlocked = true;
                deliver();
                Call(typeof(VendingLease), "Identify", "Postfix", target);
                afterUnlock?.Invoke();
                Call(typeof(VendingLease), patch, "Postfix", args);
                if (repeat) Call(typeof(VendingLease), patch, "Postfix", args);
            }
            finally { Call(typeof(VendingLease), patch, "Finalizer", args); }
        }

        static decimal NetCash(Book b, Flow flow) => b.Journal.SelectMany(e => e.Lines)
            .Where(l => l.Flow == flow).Sum(l => l.Delta(A.Cash));

        static void DeviceOrders(bool fountain)
        {
            string id = fountain ? "VENDING_FOUNTAIN" : "VENDING_MACHINE";
            var b = Start();
            Client.identifier = "landlordVending";
            var body = UnlockDevice(fountain);
            Economy.Audit(b);
            Check(b.Lots.Count == 2 && b.Lots[Economy.Key(body)].Account == A.Equipment &&
                b.Lots.Values.All(l => !l.Missing && l.Cost == 0 && l.Qty == 1) &&
                b.Journal.Skip(1).All(e => e.Kind == Kind.Gift && e.Lines.Count == 0), id + " lease has no cash leg");

            foreach (int cash in new[] { 51, 17, 0 })
            {
                b = Start();
                // A stale client must not turn the nested unlock into a second receipt.
                Client.identifier = "landlordVending";
                NetworkOrder(id, cash, () => body = UnlockDevice(fountain), cash == 17 ? "Legacy" : "Wild");
                b = Reload(b);
                Economy.Audit(b);
                var core = body.FindAllChildItems().Single();
                Check(b.Lots.Count == 2 && b.Lots.Values.All(l => l.Qty == 1 && !l.Missing) &&
                    b.Lots[Economy.Key(body)].Cost == cash && b.Lots[Economy.Key(core)].Cost == 0 &&
                    b.Balance(A.Equipment) == cash && b.Cash == Store.playerCash && NetCash(b, Flow.Investing) == -cash &&
                    b.Balance(A.Expense) == 0 && b.Journal.Count == 3, id + " actual Wild cash " + cash + " after reload");
            }

            b = Start();
            NetworkOrder(id, 15, () => { });
            Check(b.Lots.Count == 0 && b.Cash == 100 && b.Journal.Last().Id.StartsWith("network.device.undelivered#"),
                id + " paid but undelivered");
            b = Start();
            NetworkOrder(id, 15, () => UnlockDevice(fountain), reported: 14);
            Check(b.Lots.Count == 0 && b.Cash == 100 && b.Journal.Last().Id.StartsWith("network.mismatch#"),
                id + " inconsistent payment");
            b = Start();
            NetworkOrder(id, 15, () => UnlockDevice(fountain, false));
            Check(b.Lots.Count == 1 && b.Balance(A.Equipment) == 15, id + " missing core does not lose the body");
            b = Start();
            UnlockDevice(fountain);
            Check(b.Lots.Count == 0 && b.Journal.Count == 1, id + " unrelated unlock");
        }

        static void UpgradeDevice(string patch, GameItem core, GameItem supply, bool consume)
        {
            object[] args = { supply, null };
            Call(typeof(ExtraEconomy), patch, "Prefix", args);
            if (consume) supply.Destroy();
            Call(typeof(ExtraEconomy), patch, "Postfix", core, args[1]);
        }

        static void Upgrades(bool fountain)
        {
            var b = Start();
            Client.identifier = "landlordVending";
            var body = UnlockDevice(fountain);
            var core = body.FindAllChildItems().Single();
            var supply = Stock.Add("part");
            Buy(supply, 9);
            const string appeal = "VendingMachineHelperUpgradeAttractiveness";
            const string capacity = "VendingMachineHelperUpgradeCapacity";
            int before = b.Journal.Count;
            UpgradeDevice(appeal, core, supply, false);
            Check(b.Journal.Count == before && b.Balance(A.Equipment) == 0, body.identifier + " retained part");
            UpgradeDevice(appeal, core, supply, true);
            if (!fountain)
            {
                supply = Stock.Add("wood");
                Buy(supply, 7);
                UpgradeDevice(capacity, core, supply, true);
            }
            Economy.Audit(b);
            int cost = fountain ? 9 : 16;
            Check(b.Lots[Economy.Key(body)].Cost == cost && b.Lots[Economy.Key(core)].Cost == 0 &&
                b.Balance(A.Equipment) == cost && b.Balance(A.Goods) == 0 && b.Balance(A.Raw) == 0 &&
                b.Cash == 100 - cost && b.Journal.All(e => !e.Missing), body.identifier + " upgrade targets the body");
            core.MoveTo(Stock);
            supply = Stock.Add("part");
            Buy(supply, 5);
            UpgradeDevice(appeal, core, supply, true);
            Check(b.Journal.Last().Id.StartsWith("upgrade.unmatched#") && b.Balance(A.Equipment) == cost,
                body.identifier + " detached core cannot capitalize a part");
        }

        static void CollectTill(GameItem device)
        {
            object[] args = { device, null };
            Call(typeof(Economy), "VendingCollection", "Prefix", args);
            Store.playerCash += device.till;
            device.till = 0;
            Call(typeof(Economy), "VendingCollection", "Postfix", args);
        }

        static void VendingSales()
        {
            var b = Start();
            Client.identifier = "landlordVending";
            var machine = UnlockDevice(false);
            var fountain = UnlockDevice(true);
            var shelf = new GameInventory { parent = machine };
            var waterSlot = new GameSlotInventory { parent = fountain };
            object[] stock = { shelf, null }, water = { waterSlot, fountain, null };
            int before = b.Journal.Count;
            Call(typeof(Economy), "VendingStock", "Prefix", stock);
            Call(typeof(Economy), "VendingStock", "Postfix", stock);
            Call(typeof(ExtraEconomy), "Fountain", "Prefix", water);
            Call(typeof(ExtraEconomy), "Fountain", "Postfix", fountain, water[2]);
            Check(b.Journal.Count == before, "empty shelf and missing water source");

            var sold = shelf.Add("sale");
            Buy(sold, 9);
            Buy(sold.children.Add("insert"), 2);
            Buy(shelf.Add("unsold"), 6);
            before = b.Journal.Count;
            Call(typeof(Economy), "VendingStock", "Prefix", stock);
            Call(typeof(Economy), "VendingStock", "Postfix", stock);
            Check(b.Journal.Count == before && b.Balance(A.Goods) == 17, "no sale leaves stocked items intact");
            Call(typeof(Economy), "VendingStock", "Prefix", stock);
            sold.Destroy();
            machine.till = 23;
            Call(typeof(Economy), "Vending", "Postfix", 23);
            Call(typeof(Economy), "VendingStock", "Postfix", stock);
            Check(b.Balance(A.Cost) == 11 && b.Balance(A.Goods) == 6 && b.Balance(A.Receivable) == 23 &&
                b.Balance(A.Sales) == -23 && b.Cash == 83, "shelf sale includes children and retains unsold stock");

            var source = waterSlot.Add("water", value: 30);
            source.containerPrice = 10;
            source.volume = 100;
            Buy(source, 20);
            Call(typeof(ExtraEconomy), "Fountain", "Prefix", water);
            source.volume = 60;
            fountain.till = 12;
            Call(typeof(Economy), "Fountain", "Postfix", 12);
            Call(typeof(ExtraEconomy), "Fountain", "Postfix", fountain, water[2]);
            var lot = b.Lots[Economy.Key(source)];
            Check(lot.Qty == 1 && lot.Cost == 14 && b.Balance(A.Cost) == 17 &&
                b.Balance(A.Receivable) == 35 && b.Balance(A.Sales) == -35 && b.Cash == 63,
                "fountain releases only sold liquid and preserves the container");
            b = Reload(b);
            object[] partial = { machine, null };
            Call(typeof(Economy), "VendingCollection", "Prefix", partial);
            Call(typeof(Economy), "VendingCollection", "Postfix", partial);
            Check(b.Balance(A.Receivable) == 35 && b.Cash == 63, "unemptied till does not settle a receivable");
            CollectTill(machine);
            Check(b.Balance(A.Receivable) == 12 && b.Cash == 86, "machine withdrawal leaves fountain proceeds due");
            CollectTill(fountain);
            before = b.Journal.Count;
            CollectTill(machine);
            CollectTill(fountain);
            Check(b.Journal.Count == before && b.Cash == 98 && b.Cash == Store.playerCash &&
                b.Balance(A.Receivable) == 0 && b.Balance(A.Sales) == -35 && NetCash(b, Flow.Operating) == -2,
                "collection recognizes no second sale or repeated receipt");

            b = Start();
            machine = Install(false);
            machine.till = 19;
            Install(true).till = 7;
            Economy.Import(b);
            CollectTill(machine);
            Check(b.Cash == 119 && b.Balance(A.Receivable) == 7 && b.Balance(A.Sales) == 0,
                "opening tills settle without new revenue");
        }

        static void VendingAndLease()
        {
            DeviceOrders(false);
            DeviceOrders(true);
            WildGifts();
            var b = Start();
            NetworkOrder("generic", 4, () => { });
            NetworkOrder("another", 0, () => { });
            Check(b.Cash == 96 && b.Balance(A.Expense) == 4 && b.Journal.Count == 2 &&
                NetCash(b, Flow.Operating) == -4, "ordinary upgrades expense only the cash component");
            b = Start();
            NetworkOrder("generic", 4, () => { }, wrongUpgrade: true);
            Check(b.Cash == 100 && b.Journal.Last().Id.StartsWith("network.mismatch#"), "foreign upgrade identity");
            b = Start();
            object[] scope = { null };
            Call(typeof(VendingLease), "Wild", "Prefix", scope);
            Call(typeof(VendingLease), "Wild", "Finalizer", scope);
            Call(typeof(Economy), "Network", "Postfix", 4);
            Check(b.Cash == 100 && b.Journal.Last().Id.StartsWith("network.unmatched#"),
                "aborted order leaves no open payment scope");
            Upgrades(false);
            Upgrades(true);
            VendingSales();
            ShopLease();
        }
    }
}
