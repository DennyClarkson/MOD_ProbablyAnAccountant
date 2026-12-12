using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static void OfferKitItem(GameItem item, GameInventory target = null) =>
            Call(typeof(VendingLease), "CounterOffer", "Prefix", target ?? Stock, item);

        static GameItem DeliverKitItem(string id, int uid = 0)
        {
            var item = new GameInventory().Add(id, uniqueId: uid);
            OfferKitItem(item);
            item.MoveTo(Stock);
            return item;
        }

        static void WildGifts()
        {
            Start();
            var b = Main.Current = new Book("kit", 8);
            Store.playerCash = 247;
            b.Opening(A.Cash, Store.playerCash);
            NetworkOrder("VENDING_MACHINE", 0, () => UnlockDevice(false));
            NetworkOrder("VENDING_FOUNTAIN", 0, () => UnlockDevice(true));
            int first = b.Journal.Count;
            NetworkOrder("WINEMAKER", 0, () => {
                int uid = 100;
                foreach (string id in new[] {
                    "wine_yeast", "wine_yeast", "wine_yeast", "wine_bottle", "wine_bottle", "wine_bottle",
                    "wine_berry", "wine_berry", "water_ration", "magnifier", "wine_book" })
                    DeliverKitItem(id, uid++);
            }, repeat: true);
            b = Reload(b);
            Economy.Audit(b);
            Check(b.Cash == 247 && b.Cash == Store.playerCash && b.Lots.Count == 15 && first == 5 &&
                b.Lots.Values.All(l => l.Qty == 1 && KnownGift(l)) && b.Journal.Count == first + 11 &&
                b.Journal.Skip(first).All(e => e.Id.StartsWith("network.grant#") && e.Day == 8 &&
                    e.Kind == Kind.Gift && e.Lines.Count == 0 && !e.Missing && !e.Estimated) &&
                b.Balance(A.Suspense) == 0 && b.Balance(A.Expense) == 0,
                "D8 favor-only winemaker kit, 11 gifts and neither vending installation counted twice");

            b = Start();
            var stack = Stock.Add("wine_yeast", qty: 2);
            Buy(stack, 18);
            NetworkOrder("WINEMAKER", 17, () => {
                var staging = new GameInventory();
                for (int i = 0; i < 3; i++)
                {
                    var packet = staging.Add("wine_yeast");
                    OfferKitItem(packet);
                    if (i < 2) stack.unitCount++;
                    packet.Destroy();
                }
                var guide = staging.Add("wine_book");
                OfferKitItem(guide);
                guide.MoveTo(EmporiumEntry.Instance.hidden);
                EmporiumEntry.Instance.aliases.Add(guide);
                var glass = staging.Add("magnifier");
                OfferKitItem(glass);
                glass.MoveTo(Stock.Add("foreign").children);
            }, "Legacy", repeat: true);
            Economy.Audit(b);
            Check(b.Lots.Count == 2 && b.Lots["pool/wine_yeast"].Qty == 4 && b.Lots["pool/wine_yeast"].Cost == 18 &&
                KnownGift(b.Lots["pool/wine_book"]) && b.Lots["pool/wine_book"].Qty == 1 && b.Cash == 65 &&
                b.Balance(A.Expense) == 17 && NetCash(b, Flow.Operating) == -35 && b.Journal.Count == 5,
                "Wild cash supplement once, merged stack, partial delivery, overflow and foreign container");

            b = Start();
            var old = Stock.Add("part");
            Buy(old, 7);
            NetworkOrder("RETIRED_FARMER", 20, () => {
                var unit = new GameInventory().Add("hydroponic", uniqueId: 66);
                unit.machine = true;
                var cell = unit.children.Add("battery", uniqueId: 67);
                cell.charge = 30;
                old.MoveTo(unit.children);
                OfferKitItem(unit);
                OfferKitItem(cell);
                unit.MoveTo(Stock);
                EmporiumEntry.Instance.aliases.Add(cell);
            });
            b = Reload(b);
            Economy.Audit(b);
            Check(b.Lots.Count == 4 && b.Lots["item/66/hydroponic"].Account == A.Equipment &&
                b.Lots["power/item/67/battery"].Qty == 30 && b.Lots["pool/part"].Cost == 7 &&
                b.Lots["pool/part"].Qty == 1 && b.Lots.Values.Where(l => l.Type != "part").All(KnownGift) &&
                b.Cash == 73 && b.Balance(A.Expense) == 20 && b.Balance(A.Equipment) == 0 &&
                NetCash(b, Flow.Investing) == 0 && b.Journal.Count == 6,
                "starter equipment, attached cell and charge once, old stock keeps cost");

            b = Start();
            NetworkOrder("WATER_TRADER", 0, () => {
                var box = new GameInventory().Add("water_test_container");
                box.children.Add("water_test_strip", qty: 4);
                OfferKitItem(box);
                OfferKitItem(box);
                box.MoveTo(Stock);
                b.Gift("specific", Economy.Describe(box));
            });
            Economy.Audit(b);
            Check(b.Lots["pool/water_test_strip"].Qty == 4 && b.Lots["pool/water_test_container"].Qty == 1 &&
                b.Journal.Count == 3 && b.Journal.Last().Id.StartsWith("network.grant#"),
                "Wild receipt excludes a nested observer's gift and duplicate item callbacks");

            b = Start();
            Stock.Add("wine_yeast", qty: 2);
            NetworkOrder("WINEMAKER", 0, () => {
                var packet = DeliverKitItem("wine_yeast");
                b.Gift("other", Economy.Describe(packet));
            });
            Check(b.Lots["pool/wine_yeast"].Qty == 1 && b.Journal.Count == 2,
                "older unrecorded units cannot mask a nested Wild receipt");

            b = Start();
            DeliverKitItem("magnifier");
            NetworkOrder("RUINED_MACHINE_UNLOCK", 0, () => DeliverKitItem("screwdriver"));
            NetworkOrder("WINEMAKER", 0, () => {
                Stock.Add("wine_berry");
                var staging = new GameInventory();
                var wrong = staging.Add("wine_yeast");
                OfferKitItem(wrong, staging);
                wrong.MoveTo(Stock);
                var bought = staging.Add("wine_bottle");
                bought.tags["BOUGHT_PRICE_TAG"] = 12;
                OfferKitItem(bought);
                bought.MoveTo(Stock);
                var failed = staging.Add("wine_book");
                OfferKitItem(failed);
                failed.Destroy();
            }, afterUnlock: () => DeliverKitItem("water_ration"));
            Check(b.Journal.Count == 1 && b.Lots.Count == 0, "no grants outside a matching counter delivery");

            b = Start();
            NetworkOrder("WINEMAKER", 5, () => { DeliverKitItem("wine_bottle"); Store.playerCash--; });
            Check(b.Cash == 100 && b.Lots.Count == 0 && b.Journal.Last().Id.StartsWith("network.mismatch#"),
                "unexpected payment after Wild stats prevents both gift and expense");
            b = Start();
            NetworkOrder("WINEMAKER", 0, () => {
                DeliverKitItem("wine_berry");
                Store.networkUpgrade["WINEMAKER"].unlocked = false;
            });
            Check(b.Lots.Count == 0 && b.Journal.Last().Id.StartsWith("network.mismatch#"),
                "unconfirmed unlock cannot establish a Wild gift");
            b = Start();
            NetworkOrder("WINEMAKER", 0, () => { DeliverKitItem("wine_book"); Reload(b); });
            Check(Main.Current != b && b.Journal.Count == 1 && Main.Current.Journal.Count == 1,
                "Wild purchase does not cross a book reload");
        }
    }
}
