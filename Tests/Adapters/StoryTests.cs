using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static void Barter(Action settle, bool free = true)
        {
            Client.barterOffer.isFreeReward = free;
            object[] args = { null };
            Call(typeof(Economy), "Barter", "Prefix", args);
            settle();
            Call(typeof(Economy), "Barter", "Postfix", args);
        }

        static void Sale(GameItem item, int cash) =>
            Call(typeof(Economy), "Sale", "Postfix", item, cash, Client);

        static void Inventory()
        {
            var b = Start();
            var shop = EmporiumEntry.Instance;
            var player = shop.cassettePlayer = new GameInventory().Add("player");
            var tape = player.children.Add("tape");
            var fixture = Stock.Add("fixture", uniqueId: -101);
            var contents = fixture.children.Add("contents");
            var hidden = shop.hidden.Add("hidden");
            var late = shop.afterHours.Add("late");
            var parked = shop.offsite.Add("parked");
            shop.aliases.Add(parked);
            Stock.Add("foreign");
            var owned = Economy.Stock();
            Check(owned.Count == 5 && owned.ToHashSet().SetEquals(new[] { tape, contents, hidden, late, parked }),
                "hidden and after-hours stock, cassette, fixture contents and overlapping references");
            Economy.Import(b);
            Check(b.Lots.Count == 5 && b.Lots.Values.All(l => l.Qty == 1), "opening stock counts each item once");

            int before = b.Journal.Count;
            shop.aliases.Clear();
            tape.MoveTo(Stock);
            parked.MoveTo(shop.hidden);
            hidden.MoveTo(shop.offsite);
            late.MoveTo(player.children);
            contents.MoveTo(shop.afterHours);
            Economy.Audit(b);
            Check(b.Journal.Count == before && b.Cash == 100 && b.Balance(A.Suspense) == 0 &&
                b.Lots.Values.All(l => l.Qty == 1), "moving between inventory roots creates no gain or loss");
        }

        static void Trades()
        {
            const string reward = "portable_water_purifier";
            var b = Start();
            var gift = new GameInventory().Add(reward);
            Barter(() => { });
            Check(b.Journal.Count == 1, "browsing a reward");
            Barter(() => { gift.MoveTo(Stock); Client.isBusinessComplete = true; });
            var lot = b.Lots[Economy.Key(gift)];
            Check(lot.Cost == 0 && !lot.Missing && b.Cash == 100 && b.Journal.Last().Kind == Kind.Gift,
                "confirmed reward has known zero cost");
            Barter(() => { });
            Economy.Audit(b);
            Check(b.Journal.Count == 2, "repeat confirmation and audit do not duplicate the gift");
            b = Reload(b);
            Check(b.Lots[Economy.Key(gift)].Qty == 1 && b.Cash == 100, "reward survives checkpoint");

            b = Start();
            Barter(() => { Client.isBusinessComplete = true; Stock.Add(reward); Store.playerCash--; });
            Check(b.Journal.Last().Kind == Kind.Issue && !b.Lots.Any(), "reward with unexpected cash");
            b = Start();
            Barter(() => { Client.isBusinessComplete = true; Stock.Add(reward); }, false);
            Check(b.Journal.Last().Kind == Kind.Issue && !b.Lots.Any(), "one-sided ordinary barter");
            b = Start();
            var old = Stock.Add("old");
            Buy(old, 14);
            Barter(() => { Client.isBusinessComplete = true; old.Destroy(); gift = Stock.Add(reward); }, false);
            Check(!b.Lots.ContainsKey(Economy.Key(old)) && b.Lots[Economy.Key(gift)].Net == 14 &&
                b.Cash == 86 && b.Balance(A.Wip) == 0, "ordinary barter carries cost without cash");
            b = Start();
            Barter(() => { Client.isBusinessComplete = true; Stock.Add(reward); Main.Current = new Book("other", 1); });
            Check(b.Journal.Count == 1 && Main.Current.Journal.Count == 0, "barter across a book change");

            b = Start();
            Client.identifier = "eleanor4";
            var food = Stock.Add("food");
            food.children.Add("foreign");
            Buy(food, 10);
            Sale(food, 0);
            Check(b.Balance(A.Draw) == 10 && b.Balance(A.Cost) == 0 && b.Cash == 90 && b.Journal.Count == 3,
                "zero-price food aid excludes unowned contents");
            food.MoveTo(null);
            Sale(food, 0);
            Check(b.Journal.Count == 3, "food already handed over");
            b = Start();
            Client.identifier = "eleanor4";
            food = Stock.Add("food");
            Buy(food, 10);
            Sale(food, 12);
            Check(b.Balance(A.Draw) == 0 && b.Balance(A.Cost) == 10 && b.Cash == 102, "paid sale");
            Sale(food, 12);
            Check(b.Cash == 102 && b.Journal.Count == 3, "duplicate sale with unchanged counters");
        }

        static void Settle(string method, Action change, bool repeatNotification = false)
        {
            var targets = (IEnumerable<MethodBase>)Call(typeof(Story), null, "Targets");
            var target = targets.Single(t => t.Name.EndsWith("." + method, StringComparison.Ordinal));
            object[] args = { target, null };
            Call(typeof(Story), null, "Prefix", args);
            change();
            Call(typeof(Story), null, "Postfix", args[1]);
            if (repeatNotification) Call(typeof(Story), null, "Postfix", args[1]);
        }

        static void StoryActions()
        {
            ModHelper.Version = "unsupported";
            Check(!(bool)Call(typeof(Story), null, "Prepare"), "unsupported game version skips story rules");
            ModHelper.Version = "1.0.1.5";
            Check((bool)Call(typeof(Story), null, "Prepare"), "synthetic story targets registered");
            GeorgioGifts();
            TrainingGifts();
            SupplierGifts();
            var b = Start();
            const string farewell = "<Eleanor9>b__1", perfume = "self_refilling_neuroactive_perfume";
            Settle(farewell, () => Stock.Add(perfume));
            Check(b.Lots["pool/" + perfume].Cost == 0 && b.Cash == 100, "farewell gift");
            Settle(farewell, () => { });
            Check(b.Lots["pool/" + perfume].Qty == 1 && b.Journal.Count == 2, "no extra delivery");

            const string trap = "<AddEleanorCrateTrap>b__1", report = "<CreateEleanorUncle>b__3";
            b = Start();
            var box = Stock.Add("luxury_supply_crate");
            box.children.Add("wood", 2, uniqueId: 7);
            var wood = Stock.Add("wood", 3, uniqueId: 8);
            Buy(box, 7);
            Buy(wood, 6);
            Buy(box.children.childItems.Single(), 4);
            Settle(report, () => { box.MoveTo(null); box.MoveTo(Stock); });
            Check(b.Journal.Count == 4, "failed arrest restores ownership");
            Settle(trap, () => box.MoveTo(null));
            Check(!b.Lots.ContainsKey(Economy.Key(box)) && b.Lots["pool/wood"].Qty == 3 &&
                b.Balance(A.Loss) == 11 && b.Cash == 83, "surrender includes only the lost share of pooled contents");
            Settle(trap, () => box.Destroy());
            Check(b.Journal.Count == 6, "later destruction ignored");
            b = Start();
            box = Stock.Add("luxury_supply_crate");
            wood = box.children.Add("wood");
            Buy(box, 7);
            Buy(wood, 2);
            Settle(report, () => { wood.MoveTo(Stock); box.Destroy(); });
            Check(b.Balance(A.Loss) == 7 && b.Lots["pool/wood"].Net == 2, "returned contents retain cost");

            b = Start();
            Settle("PayGeorgioForFood", () => Store.playerCash -= 9);
            Check(b.Balance(A.Draw) == 9 && b.Cash == 91 && b.Journal.Last().Lines.Single().Flow == Flow.Financing,
                "actual aid payment is a financing outflow");
            Settle("OnGoodKill", () => {
                Store.playerCash += 5;
                b.Post("nested", A.Cash, A.Other, 5, Flow.Operating);
            });
            Check(b.Cash == 96 && b.Journal.Count == 3, "nested settlement has priority");
            Settle("OnGoodKill", () => Store.playerCash--);
            Check(b.Cash == 96 && b.Journal.Last().Kind == Kind.Issue, "reversed reward is flagged");
        }

        static bool KnownGift(Lot lot) => lot.Net == 0 && !lot.Missing && !lot.Estimated;

        static void GeorgioGifts()
        {
            const string luck = "<CreateGeorgioLuckIntro>b__7_0", loan = "<CreateGeorgioLoan>b__5";
            var b = Start();
            Settle(luck, () => Stock.Add("liquid_luck", value: 100, uniqueId: 22), repeatNotification: true);
            Settle(luck, () => { });
            Check(KnownGift(b.Lots["item/22/liquid_luck"]) && b.Cash == 100 && b.Journal.Count == 2 &&
                b.Journal.Last().Id.StartsWith("story.georgio.luck.grant#"), "Georgio gives one free bottle");
            var paid = Stock.Add("liquid_luck", value: 100, uniqueId: 23);
            Store.playerCash -= 80;
            Store.runStats.stockSpent += 80;
            Call(typeof(Economy), "Purchase", "Postfix", paid, 80);
            Economy.Audit(b);
            Check(b.Journal.Count == 3 && b.Cash == 20 && b.Lots[Economy.Key(paid)].Cost == 80 &&
                b.Balance(A.Suspense) == 0, "later paid bottle keeps its own purchase price");
            var free = Stock.childItems.Single(i => i.uniqueId == 22);
            Store.playerCash += 70;
            Store.runStats.totalSales += 70;
            Store.runStats.itemsSold++;
            Sale(free, 70);
            free.MoveTo(null);
            Economy.Audit(b);
            Check(b.Cash == 90 && b.Balance(A.Sales) == -70 && b.Balance(A.Cost) == 0 &&
                b.Lots.Single().Value.Net == 80 && !b.Journal.Last().Missing && b.Journal.Count == 4,
                "selling the gift releases zero cost and leaves the paid bottle intact");

            foreach (int amount in new[] { 25, 50 })
            {
                b = Start();
                string method = amount == 25 ? loan : "<CreateGeorgioLoan>b__7";
                Settle(method, () => {
                    Store.playerCash -= amount;
                    Store.runStats.georgioLent += amount;
                    Call(typeof(Economy), "Advance", "Postfix", amount);
                    Stock.Add("scav_token", value: 100);
                }, repeatNotification: true);
                b = Reload(b);
                Settle(method, () => { });
                Economy.Audit(b);
                Check(b.Journal.Count == 3 && b.Cash == 100 - amount && b.Balance(A.Receivable) == amount &&
                    b.Journal.Single(e => e.Kind == Kind.Post).Lines.Single().Flow == Flow.Investing &&
                    KnownGift(b.Lots["pool/scav_token"]) && b.Lots["pool/scav_token"].Qty == 1 &&
                    b.Journal.Last().Id.StartsWith("story.georgio.loan.grant#"),
                    "one nested advance and one token after reload, principal " + amount);
            }

            b = Start();
            Settle(loan, () => {
                Store.playerCash -= 25;
                Store.runStats.georgioLent += 25;
                Call(typeof(Economy), "Advance", "Postfix", 25);
                Stock.Add("scav_token").Destroy();
            });
            Check(b.Journal.Count == 2 && b.Cash == 75 && !b.Lots.Any(), "unplaced token does not cancel the loan");
            b = Start();
            Settle(loan, () => Store.playerCash -= 25);
            Check(b.Journal.Last().Kind == Kind.Issue && b.Cash == 100 && b.Balance(A.Receivable) == 0,
                "loan observer never infers principal from an unmatched debit");
            b = Start();
            Settle(loan, () => {
                Store.playerCash -= 25;
                b.Post("other", A.Expense, A.Cash, 25, Flow.Operating);
                Stock.Add("scav_token");
            });
            Check(b.Journal.Last().Kind == Kind.Issue && b.Cash == 75 && b.Balance(A.Receivable) == 0 && !b.Lots.Any(),
                "equal payment without a receivable cannot stand in for an advance");
            b = Start();
            Settle(luck, () => { Store.playerCash++; Stock.Add("liquid_luck"); });
            Check(b.Journal.Last().Kind == Kind.Issue && b.Cash == 100 && !b.Lots.Any(),
                "unexpected cash prevents a gratuitous receipt");
        }

        static void TrainingGifts()
        {
            const string display = "<CreateMentorDisplayCase>b__5_0", promote = "<CreatePromotionOffer>b__0";
            var b = Start();
            Settle("<MentorAfterhoursDialog>b__13_0", () => {
                Stock.Add("topical_bandage_item");
                Stock.Add("fanny_pack");
            });
            Settle("<CreateMentorClientVisualInspection>b__3_0", () => {
                Stock.Add("cigarette_guide");
                Stock.Add("cigarette_color");
                Stock.Add("magnifier");
            });
            Settle(display, () => { Stock.Add("sign_food"); Stock.Add("sign_household"); });
            Economy.Audit(b);
            Check(b.Lots.Count == 7 && b.Lots.Values.All(KnownGift) && b.Cash == 100 &&
                b.Journal.Skip(1).All(e => e.Id.StartsWith("story.mentor.grant#") && !e.Lines.Any()),
                "tutorial supplies and display signs have no purchase or sales leg");
            foreach (string sign in new[] { "sign_water", "sign_ruined_machine" })
            {
                b = Start();
                Settle(display, () => Stock.Add(sign));
                Check(b.Lots.Single().Value.Type == sign && KnownGift(b.Lots.Single().Value),
                    "specialized display lesson, " + sign);
            }

            b = Start();
            b.Opening(A.Cash, 500);
            Store.playerCash += 500;
            Settle(promote, () => { });
            Check(b.Journal.Count == 2, "deferred promotion has no fee or book");
            Settle(promote, () => { Store.playerCash -= 106; Stock.Add("ribwich_guide", value: 50); },
                repeatNotification: true);
            Settle(promote, () => { Store.playerCash -= 128; Stock.Add("fuel_guide", value: 50); });
            Settle(promote, () => Store.playerCash -= 149);
            Economy.Audit(b);
            Check(b.Cash == 217 && b.Balance(A.Expense) == 383 && b.Lots.Count == 2 && b.Lots.Values.All(KnownGift) &&
                b.Journal.Count(e => e.Id.StartsWith("story.appraisal.promotion.grant#")) == 2 &&
                b.Journal.Where(e => e.Kind == Kind.Post).All(e => e.Lines.Single().Flow == Flow.Operating),
                "three fees, two new promotion guides and no repeated fee at audit");
            b = Start();
            Buy(Stock.Add("ribwich_guide"), 15);
            Settle(promote, () => Store.playerCash -= 70);
            Check(b.Cash == 15 && b.Balance(A.Expense) == 70 && b.Lots["pool/ribwich_guide"].Cost == 15 &&
                b.Lots["pool/ribwich_guide"].Qty == 1, "pre-owned guide keeps cost when promotion adds no copy");
        }

        static void SupplierGifts()
        {
            const string dividend = "HandleDividends";
            foreach (string method in new[] { "<CreateCourrierBeerFree>b__1_0", dividend })
            {
                var b = Start();
                Settle(method, () => {
                    var crate = Stock.Add("beerCase", uniqueId: 100);
                    for (int i = 0; i < 8; i++) crate.children.Add("red_beer", uniqueId: i + 1);
                    EmporiumEntry.Instance.aliases.Add(crate.children.childItems.First());
                });
                b = Reload(b);
                Settle(method, () => { });
                Economy.Audit(b);
                string source = method == dividend ? "story.shareholder.grant#" : "story.supplier.grant#";
                Check(b.Lots.Count == 9 && b.Lots.Values.All(KnownGift) && b.Cash == 100 &&
                    b.Journal.Count == 10 && b.Journal.Skip(1).All(e => e.Id.StartsWith(source)),
                    "one case and eight distinct bottles after reload, " + method);
            }

            var stock = Start();
            var ore = Stock.Add("common_ore", 2);
            Buy(ore, 18);
            Settle("<CreateCourrierMiningFree>b__3_0", () => ore.unitCount += 3);
            Settle("<CreateCourrierChemFree>b__5_0", () => Stock.Add("dream_dust", 8));
            Settle("<CreateCourrierPharmaFree>b__7_0", () => Stock.Add("pink_injector", 6));
            Check(stock.Lots["pool/common_ore"].Qty == 5 && stock.Lots["pool/common_ore"].Cost == 18 &&
                stock.Lots["pool/dream_dust"].Qty == 8 && stock.Lots["pool/pink_injector"].Qty == 6,
                "supplier samples add only the quantity placed and preserve paid stock cost");
            Settle(dividend, () => ore.unitCount += 6);
            Settle(dividend, () => Stock.Add("dream_dust", 8));
            Settle(dividend, () => Stock.Add("pink_injector", 5));
            Economy.Audit(stock);
            Check(stock.Lots["pool/common_ore"].Qty == 11 && stock.Lots["pool/common_ore"].Cost == 18 &&
                stock.Lots["pool/dream_dust"].Qty == 16 && stock.Lots["pool/pink_injector"].Qty == 11 &&
                stock.Journal.Count == 8 && stock.Cash == 82 && stock.Balance(A.Suspense) == 0 &&
                stock.Balance(A.Other) == 0 && stock.Balance(A.Sales) == 0,
                "stock dividends remain distinct from the courier and leave profit unchanged");
        }
    }
}
