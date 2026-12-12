using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static void ReturnedWaste()
        {
            const string morning = "OnShutterDoorOpenMorning", visit = "<CreateGeorgioNuclearWaste>b__9_0";
            GameItem Barrel(int id) => Tagged(EmporiumEntry.Instance.frontInvinvElement
                .Add("nuclear_waste", value: 0, uniqueId: id), "HAZARDOUS_WASTE_TAG");

            var b = GiftDay(16);
            var data = Store.storeClientData;
            GameItem barrel = null;
            Settle("TakeNuclearWaste", () => { barrel = Barrel(31); Store.playerCash += 100; });
            ClearCounter(() => { data.nuclearWasteLeftOnCounter++; barrel.Destroy(); });
            Economy.Audit(b);
            b.Close(16, Store.playerCash);
            b = Reload(b);
            Store.skipIntro = true;
            Settle(morning, () => { barrel = Barrel(32); data.nuclearWasteLeftOnCounter = 0; }, true);
            Economy.Audit(b);
            Check(b.Lots.Count == 1 && KnownGift(b.Lots[Economy.Key(barrel)]) &&
                b.Journal.Last().Id.StartsWith("story.waste.counter.grant#") && !b.Journal.Any(e => e.Missing) &&
                b.Cash == 200 && b.Balance(A.Sales) == -100 && b.Balance(A.Loss) == 0,
                "day 17 counter return restores zero-cost stock after overnight destruction without a second fee");

            barrel.MoveTo(Ground);
            ReturnFromTrip(() => { data.nuclearWasteDumped++; barrel.MoveTo(null); });
            Economy.Audit(b);
            Check(!b.Lots.Any() && b.Journal.Last().Id.StartsWith("afterhours.abandon#"),
                "leaving the barrel on the ground removes it before Georgio's visit");
            b.Close(17, Store.playerCash);
            b = Reload(b);
            Settle(visit, () => { barrel = Barrel(33); data.nuclearWasteDumped = 0; }, true);
            Settle(visit, () => { });
            Economy.Audit(b);
            b.Close(18, Store.playerCash);
            b = Reload(b);
            var report = new Report(b, 16, 18);
            Check(b.Lots.Count == 1 && KnownGift(b.Lots[Economy.Key(barrel)]) &&
                b.Journal.Count(e => e.Id.StartsWith("story.waste.georgio.grant#")) == 1 &&
                report.Verified && report.Profit == 100 && report.Operating == 100 && b.Cash == 200,
                "Georgio return survives reload and leaves only the original service income");

            b = GiftDay(25);
            data = Store.storeClientData;
            data.nuclearWasteLeftOnCounter = 3;
            Settle(morning, () => {
                Stock.Add("injector_guide", value: 50);
                Barrel(40);
                Barrel(41).Destroy();
                data.nuclearWasteLeftOnCounter = 0;
            });
            Economy.Audit(b);
            Check(b.Lots.Count == 2 && b.Lots.Values.All(KnownGift) &&
                b.Journal.Count(e => e.Id.StartsWith("story.tutorial.grant#")) == 1 &&
                b.Journal.Count(e => e.Id.StartsWith("story.waste.counter.grant#")) == 1,
                "day 25 tutorial and partial barrel placement are independent");

            b = GiftDay(19);
            data = Store.storeClientData;
            data.nuclearWasteDumped = 2;
            Settle(visit, () => { Barrel(50).Destroy(); data.nuclearWasteDumped = 0; });
            Settle(morning, () => Barrel(51));
            Settle(visit, () => Barrel(52));
            Check(!b.Lots.Any() && b.Journal.Count == 1, "failed placement and absent return counts never create gifts");
            Economy.Audit(b);
            Check(b.Journal.Last().Kind == Kind.Base && b.Journal.Last().Missing,
                "unattributed zero-value stock still needs reconciliation");

            b = GiftDay(20);
            data = Store.storeClientData;
            data.nuclearWasteDumped = 1;
            Settle(visit, () => { Barrel(60); Barrel(61); data.nuclearWasteDumped = 0; });
            Check(!b.Lots.Any() && b.Journal.Last().Id.StartsWith("story.waste.georgio.mismatch#"),
                "more new barrels than expected stay under review");
            data.nuclearWasteLeftOnCounter = 1;
            Settle(morning, () => { Barrel(62); data.nuclearWasteLeftOnCounter = 0; Store.playerCash++; });
            Check(!b.Lots.Any() && b.Journal.Last().Id.StartsWith("story.waste.counter.mismatch#") && b.Cash == 100,
                "counter return with unexpected cash cannot become service income");

            b = GiftDay(21);
            data = Store.storeClientData;
            data.nuclearWasteLeftOnCounter = 1;
            Settle(morning, () => { Barrel(70); });
            Check(!b.Lots.Any() && b.Journal.Last().Kind == Kind.Issue, "counter reset is required");
            Settle(morning, () => { Barrel(71); Main.Current = new Book("other", 1); data.nuclearWasteLeftOnCounter = 0; });
            Check(!b.Lots.Any() && !Main.Current.Journal.Any(), "waste receipts cannot cross a ledger switch");

            b = GiftDay(22);
            data = Store.storeClientData;
            Buy(Barrel(0), 12);
            data.nuclearWasteDumped = 2;
            Settle(visit, () => Settle(visit, () => { Barrel(0); data.nuclearWasteDumped = 0; }));
            Economy.Audit(b);
            Check(b.Lots.Single().Value.Qty == 2 && b.Lots.Single().Value.Net == 12 && b.Journal.Count == 3,
                "nested partial return preserves earlier pool cost and posts once");
            data.nuclearWasteDumped = 2;
            Settle(visit, () => {
                Settle(visit, () => { Barrel(0); data.nuclearWasteDumped = 0; });
                Barrel(0);
            });
            Check(b.Lots.Single().Value.Qty == 3 && b.Journal.Last().Kind == Kind.Issue,
                "inconsistent nested receipt does not create an inferred residual");

            foreach (string conflict in new[] { "moved", "paid", "duplicate", "substitution", "changed identifier", "old day" })
            {
                b = GiftDay(23);
                data = Store.storeClientData;
                var original = Barrel(80);
                b.Gift("before", Economy.Describe(original));
                data.nuclearWasteLeftOnCounter = 1;
                Settle(morning, () => {
                    if (conflict == "old day") b.Close(23, Store.playerCash);
                    var next = Barrel(conflict == "duplicate" ? 80 : 81);
                    if (conflict == "moved") next.MoveTo(Stock);
                    if (conflict == "paid") Tagged(next, "BOUGHT_PRICE_TAG");
                    if (conflict == "substitution") original.Destroy();
                    if (conflict == "changed identifier") original.uniqueId = 82;
                    data.nuclearWasteLeftOnCounter = 0;
                });
                Check(b.Lots.Count == 1 && b.Lots.ContainsKey("item/80/nuclear_waste") &&
                    (conflict == "old day" ? b.Journal.Last().Kind == Kind.Seal : b.Journal.Last().Kind == Kind.Issue),
                    "no unsupported counter return after " + conflict);
            }
        }
    }
}
