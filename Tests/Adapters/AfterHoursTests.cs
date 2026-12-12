using System;
using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static GameInventory Ground => EmporiumEntry.Instance.afterhourInventory;
        static GameInventory Carry => EmporiumEntry.Instance.carry;

        static void SearchDump(Action place, params GameItem[] roll)
        {
            object[] args = { null };
            Call(typeof(Economy), "Scavenging", "Prefix", args);
            try
            {
                if (roll.Length > 0) Call(typeof(Economy), "ScavengedRoll", "Prefix", roll.ToList());
                place();
                Call(typeof(Economy), "Scavenging", "Postfix", args);
                Call(typeof(Economy), "Scavenging", "Postfix", args);
            }
            finally { Call(typeof(Economy), "Scavenging", "Finalizer", args); }
        }

        static void CreditFood(int kcal)
        {
            object[] args = { Ground, null };
            Call(typeof(Economy), "SerpicoFood", "Prefix", args);
            PlayerStore.GetStoreClientData().serpicoFoodKcal += kcal;
            Call(typeof(Economy), "SerpicoFood", "Postfix", args[1]);
        }

        static void ReturnFromTrip(Action transfer)
        {
            object[] args = { null };
            Call(typeof(Economy), "ReturnToShop", "Prefix", args);
            transfer();
            Call(typeof(Economy), "ReturnToShop", "Postfix", args);
            Call(typeof(Economy), "ReturnToShop", "Postfix", args);
        }

        static void StashRepairReplay()
        {
            var b = Start();
            var stash = Ground.Add("stash");
            b.Gift("discovery", Economy.Describe(stash));
            var loose = Carry.Add("scrap_metal");
            Buy(loose, 9);
            var pack = Carry.Add("compacted_scrap_metal", value: 20);
            pack.tags[MaterialCompactorHelper.COMPACTED_TAG] = 1;
            pack.tags["packed"] = 2;
            Buy(pack, 7);
            void Repair(GameItem material, bool retained)
            {
                object[] args = { material, null };
                Call(typeof(ExtraEconomy), "Stash", "Prefix", args);
                stash.tags["repairs"] = HiddenStashHelper.GetRepairs(stash) + 1;
                if (!retained) material.Destroy();
                Call(typeof(ExtraEconomy), "Stash", "Postfix", args[1]);
            }
            void FromPack(bool retained)
            {
                object[] args = { pack, stash, null };
                Call(typeof(MoreProduction), "PackedStashRepair", "Prefix", args);
                var proxy = new GameItemElement { identifier = "scrap_metal", unitCount = 1, ownedWhenDetached = true };
                Repair(proxy, retained);
                if (retained) proxy.Destroy();
                else if (pack.tags["packed"] == 1) pack.Destroy();
                else pack.tags["packed"]--;
                Call(typeof(MoreProduction), "PackedStashRepair", "Postfix", args[2]);
                Call(typeof(MoreProduction), "PackedStashRepair", "Postfix", args[2]);
            }
            FromPack(true);
            Check(b.Balance(A.Expense) == 0 && b.Lots[Economy.Key(pack)].Qty == 2,
                "Tinkerer retained the packed material despite a successful repair");
            FromPack(false);
            Check(b.Balance(A.Expense) == 3.5m && b.Lots[Economy.Key(pack)].Qty == 1
                && b.Lots[Economy.Key(loose)].Net == 9,
                "packed repair expenses one unit without taking a loose scrap proxy from stock");
            FromPack(false);
            Check(b.Balance(A.Expense) == 7 && !b.Lots.ContainsKey(Economy.Key(pack))
                && b.Lots[Economy.Key(loose)].Qty == 1,
                "destroyed last pack still accounts for the final material once");
            Repair(loose, false);
            Economy.Audit(b);
            Check(b.Balance(A.Expense) == 16 && b.Lots.Single().Key == Economy.Key(stash)
                && b.Journal.Count(e => e.Id.StartsWith("repair#")) == 3 && b.Journal.Last().Kind == Kind.Use,
                "ordinary scrap repair and packed repairs reconcile together");
        }

        static void AfterHoursReplay()
        {
            GameItem New(string id, int qty = 1) =>
                new GameInventory().Add(id, qty, uniqueId: ++Store.currentUniqueId);
            int AuditChanges(Book book)
            {
                int count = book.Journal.Count;
                Economy.Audit(book);
                return book.Journal.Count - count;
            }
            var b = Start();
            var bandage = new GameInventory().Add("hemostatic_bandage_item", value: 16, uniqueId: 798);
            SearchDump(() => bandage.MoveTo(Ground), bandage);
            Check(b.Lots[Economy.Key(bandage)].Net == 0 && b.Journal.Last().Id.StartsWith("scavenge#"),
                "found hemostatic bandage #798 has zero cost despite BASE 16");
            ReturnFromTrip(() => bandage.MoveTo(null));
            Check(b.Lots.Count == 0 && b.Journal.Last().Id.StartsWith("afterhours.abandon#")
                && b.Journal.Last().Lines.Count == 0 && !b.Journal.Last().Missing
                && b.Balance(A.Loss) == 0 && b.Cash == 100 && AuditChanges(b) == 0,
                "leaving the free bandage closes its quantity without monetary loss or a day-end discrepancy");

            b = Start();
            var refused = New("refused");
            var existing = Stock.Add("old");
            Buy(existing, 9);
            int start = b.Journal.Count;
            SearchDump(() => { });
            SearchDump(() => { refused.MoveTo(null); existing.MoveTo(Ground); }, refused);
            Check(b.Journal.Count == start && AuditChanges(b) == 0,
                "empty search, rejected roll and moving existing stock create no windfall");

            var bag = New("satchel");
            var cell = bag.children.Add("battery", value: 24, uniqueId: ++Store.currentUniqueId);
            cell.charge = 11;
            SearchDump(() => bag.MoveTo(Ground), bag, bag);
            bag.MoveTo(Carry);
            existing.MoveTo(Carry);
            ReturnFromTrip(() => { bag.MoveTo(Stock); existing.MoveTo(Stock); });
            Check(b.Journal.Count == start + 2 && b.Lots.Count == 4
                && b.Lots["power/" + Economy.Key(cell)].Qty == 11 && b.Balance(A.Goods) == 9
                && b.Balance(A.Loss) == 0 && AuditChanges(b) == 0,
                "placed bag and charged contents received once, no second receipt on return");

            b = Start();
            var target = Paper(3);
            Buy(target, 12);
            target.MoveTo(Ground);
            var source = Paper(2, owned: false);
            SearchDump(() => MergeStack(source, target), source);
            Check(b.Lots["pool/paper"].Qty == 5 && b.Lots["pool/paper"].Net == 12
                && b.Journal.Last().Kind == Kind.Gift && AuditChanges(b) == 0,
                "full scavenging merge adds only incoming units to the paid pool");
            source = Paper(3, owned: false);
            SearchDump(() => MergeStack(source, target, 1), source);
            Check(b.Lots["pool/paper"].Qty == 6 && AuditChanges(b) == 0,
                "partial placement counts the merged unit and excludes a detached remainder");
            source = Paper(3, owned: false);
            var extra = Paper(2, owned: false);
            SearchDump(() =>
            {
                MergeStack(source, target, 1);
                source.MoveTo(Ground);
                MergeStack(extra, source, 1);
                extra.MoveTo(Ground);
            }, source, extra);
            Check(b.Lots["pool/paper"].Qty == 11 && b.Lots["pool/paper"].Net == 12
                && AuditChanges(b) == 0, "split roll merging into both existing and newly placed stacks");
            target.MoveTo(Carry);
            extra.MoveTo(Carry);
            ReturnFromTrip(() => { target.MoveTo(Stock); MergeStack(extra, target); source.MoveTo(null); });
            Check(b.Lots["pool/paper"].Qty == 8 && b.Balance(A.Loss) == 3.27m
                && b.Journal.Count(e => e.Id.StartsWith("afterhours.abandon#")) == 1
                && AuditChanges(b) == 0, "return merge preserves carried stock and writes off three abandoned units");

            b = Start();
            target = Paper(3);
            Buy(target, 12);
            target.MoveTo(Ground);
            source = Paper(2, owned: false);
            SearchDump(() => target.unitCount++, source);
            Check(b.Lots["pool/paper"].Qty == 3 && !b.Journal.Any(e => e.Kind == Kind.Gift),
                "an unrelated stack increase cannot prove a rejected roll arrived");
            target.unitCount--;
            SearchDump(() => { MergeStack(source, target); target.MoveTo(null); }, source);
            Check(b.Lots["pool/paper"].Qty == 3 && b.Journal.Last().Kind == Kind.Issue,
                "a merged destination missing at settlement cannot prove a free receipt");

            b = Start();
            var paid = New("water");
            SearchDump(() => { paid.MoveTo(Ground); Buy(paid, 5); }, paid);
            Check(b.Lots[Economy.Key(paid)].Net == 5 && !b.Journal.Any(e => e.Kind == Kind.Gift),
                "nested purchase keeps its own cost");
            var stash = New("stash");
            SearchDump(() => { Store.dumpingGroundStashFound = true; stash.MoveTo(Ground); });
            paid.MoveTo(stash.children);
            OpenStash(stash, () =>
            {
                stash.tags[HiddenStashHelper.LOOTED_TAG] = 1;
                cell = stash.children.Add("battery", value: 35, uniqueId: ++Store.currentUniqueId);
                cell.charge = 24;
            });
            start = b.Journal.Count;
            stash.MoveTo(EmporiumEntry.Instance.offsite);
            SearchDump(() => stash.MoveTo(Ground));
            ReturnFromTrip(() => stash.MoveTo(EmporiumEntry.Instance.offsite));
            b = Reload(b);
            Check(b.Journal.Count == start && b.Journal.Count(e => e.Kind == Kind.Gift) == 2
                && b.Lots[Economy.Key(paid)].Net == 5 && b.Lots["power/" + Economy.Key(cell)].Qty == 24
                && AuditChanges(b) == 0, "stash discovery without a roll, later loot, parking and reload");

            b = Start();
            bag = Ground.Add("satchel", uniqueId: ++Store.currentUniqueId);
            cell = bag.children.Add("battery", value: 20, uniqueId: ++Store.currentUniqueId);
            cell.charge = 10;
            Store.playerCash -= 21;
            b.Buy("gear", 21, Economy.Parts(new[] { bag }));
            var kept = Carry.Add("kept");
            Buy(kept, 6);
            var alien = Ground.Add("foreign");
            alien.children.Add("kept");
            ReturnFromTrip(() => { });
            Check(b.Balance(A.Loss) == 0 && b.Lots.Count == 4, "unremoved ground and blocked return leave assets intact");
            ReturnFromTrip(() => { bag.MoveTo(null); alien.MoveTo(null); });
            Check(b.Balance(A.Loss) == 21 && b.Balance(A.Energy) == 0 && b.Balance(A.Goods) == 6
                && b.Lots.Single().Key == Economy.Key(kept) && AuditChanges(b) == 0,
                "abandoned owned container, battery shell and charge leave together without foreign contents");

            b = Start();
            bag = Ground.Add("bag");
            Buy(bag, 7);
            var food = bag.children.Add("snack", 2);
            food.tags[FoodItemHelper.CALORIE_VALUE_TAG] = 100;
            Buy(food, 12);
            var spare = Carry.Add("snack");
            spare.tags[FoodItemHelper.CALORIE_VALUE_TAG] = 100;
            Buy(spare, 6);
            var stored = EmporiumEntry.Instance.offsite.Add("stash");
            b.Gift("found", Economy.Describe(stored));
            var safe = stored.children.Add("snack");
            safe.tags[FoodItemHelper.CALORIE_VALUE_TAG] = 100;
            Buy(safe, 6);
            CreditFood(200);
            ReturnFromTrip(() => { spare.MoveTo(Stock); bag.MoveTo(null); });
            Check(b.Balance(A.Draw) == 12 && b.Balance(A.Loss) == 7 && b.Balance(A.Goods) == 12
                && b.Journal.Count(e => e.Id.StartsWith("story.serpico.food#")) == 1
                && b.Cash == 69 && AuditChanges(b) == 0,
                "confirmed Serpico credit covers nested food alone, excluding the container, pocket and stash");
            spare.MoveTo(Ground);
            CreditFood(0);
            ReturnFromTrip(() => spare.MoveTo(null));
            Check(b.Balance(A.Draw) == 12 && b.Balance(A.Loss) == 13 && AuditChanges(b) == 0,
                "normal food abandonment outside the story window is not aid");
            safe.MoveTo(Ground);
            CreditFood(99);
            ReturnFromTrip(() => safe.MoveTo(null));
            Check(b.Balance(A.Draw) == 12 && b.Balance(A.Loss) == 13 && b.Journal.Last().Kind == Kind.Issue,
                "mismatched calorie award leaves food for review");

            foreach (var reload in new[] { false, true })
            {
                b = Start();
                food = Ground.Add("snack");
                food.tags[FoodItemHelper.CALORIE_VALUE_TAG] = 100;
                Buy(food, 4);
                CreditFood(100);
                if (reload) b = Reload(b);
                else UnityEngine.Time.frameCount++;
                ReturnFromTrip(() => food.MoveTo(null));
                Check(b.Balance(A.Draw) == 0 && b.Balance(A.Loss) == 4 && AuditChanges(b) == 0,
                    "food proof cannot cross " + (reload ? "a book reload" : "a frame boundary"));
            }

            b = Start();
            var previous = b;
            var change = New("change");
            SearchDump(() => { change.MoveTo(Ground); b = Reload(b); }, change);
            Check(b.Lots.Count == 0 && previous.Lots.Count == 0, "a book switch cancels an in-flight search");

            b = Start();
            var ticket = FoodStamp(40, 20);
            RedeemStamp(ticket);
            GameItem ration = null;
            StationOrder("water_ration", 10, () => ration = Ground.Add("water_ration", uniqueId: ++Store.currentUniqueId));
            ReturnFromTrip(() => ration.MoveTo(null));
            Check(b.Balance(A.Loss) == 5 && b.Balance(A.Prepaid) == 15 && b.Cash == 80
                && AuditChanges(b) == 0, "abandoning commissary stock uses the recorded voucher cost once");

            StashRepairReplay();
        }
    }
}
