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

        static void Settle(string method, Action change)
        {
            var targets = (IEnumerable<MethodBase>)Call(typeof(Story), null, "Targets");
            var target = targets.Single(t => t.Name.EndsWith("." + method, StringComparison.Ordinal));
            object[] args = { target, null };
            Call(typeof(Story), null, "Prefix", args);
            change();
            Call(typeof(Story), null, "Postfix", args[1]);
        }

        static void StoryActions()
        {
            ModHelper.Version = "unsupported";
            Check(!(bool)Call(typeof(Story), null, "Prepare"), "unsupported game version skips story rules");
            ModHelper.Version = "1.0.1.5";
            Check((bool)Call(typeof(Story), null, "Prepare"), "synthetic story targets registered");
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
    }
}
