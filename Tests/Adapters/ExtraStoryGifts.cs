using System.Linq;

namespace ProbablyAccountant
{
    partial class PlayerStore
    {
        internal bool skipIntro, bannedCommissary, inspectionBought, welfare, admirer, isGamblersCoinRewardGiven;
        internal int scratchersStartedTotal;
        internal bool IsPlayerOwnThisItem(string id) =>
            EmporiumEntry.Instance.stock.Contents().Any(item => item.identifier == id);
    }

    partial class StoreStation
    {
        internal static int GetDayCounter() => Main.Current.Day;
    }

    static partial class StartingPerk
    {
        internal static bool IsBannedCommissary() => PlayerStore.Instance.bannedCommissary;
        internal static bool IsWelfareProgram() => PlayerStore.Instance.welfare;
        internal static bool IsSecretAdmirer() => PlayerStore.Instance.admirer;
    }

    static class SpecialistHelper
    {
        internal static bool IsInspectionBought() => PlayerStore.Instance.inspectionBought;
    }

    static partial class AdapterTests
    {
        static Book GiftDay(int day)
        {
            Start();
            var book = Main.Current = new Book("test", day);
            book.Opening(A.Cash, Store.playerCash);
            return book;
        }

        static void ExtraStoryGifts()
        {
            const string morning = "OnShutterDoorOpenMorning", welfare = "HandleWelfareProgram",
                admirer = "HandleSecretAdmirerOnOpenShutter", reward = "CheckGamblersCoinReward";
            var b = GiftDay(11);
            Settle(morning, () =>
            {
                Stock.Add("stamp_guide", value: 50);
                var checker = EmporiumEntry.Instance.invElement.Add("logo_checker", value: 50);
                EmporiumEntry.Instance.aliases.Add(checker);
            }, true);
            Economy.Audit(b);
            b.Close(11, Store.playerCash);
            b = Reload(b);
            var report = new Report(b, 11, 11);
            Check(b.Lots.Count == 2 && b.Lots.Values.All(KnownGift) && b.Cash == 100 &&
                b.Journal.Count(e => e.Id.StartsWith("story.tutorial.grant#")) == 2 &&
                report.Verified && report.Profit == 0 && report.Operating == 0,
                "day 11 handbook on counter and checker in main inventory survive close and reload");

            foreach (var pair in new[] { (4, "labeler"), (11, "logo_checker"), (11, "stamp_guide"), (25, "injector_guide") })
            {
                b = GiftDay(pair.Item1);
                Settle(morning, () => { });
                Settle(morning, () => Stock.Add(pair.Item2));
                Settle(morning, () => { });
                Check(b.Journal.Count == 2 && KnownGift(b.Lots["pool/" + pair.Item2]),
                    "only the item actually placed on opening is booked, " + pair.Item2);
            }
            foreach (int day in new[] { 11, 25 })
            {
                b = GiftDay(day);
                Store.skipIntro = true;
                Settle(morning, () => Stock.Add("injector_guide"));
                Store.skipIntro = false;
                Store.inspectionBought = true;
                Settle(morning, () => { Stock.Add("stamp_guide"); Stock.Add("logo_checker"); Stock.Add("injector_guide"); });
                Store.inspectionBought = false;
                Store.bannedCommissary = true;
                Settle(morning, () => Stock.Add("stamp_guide"));
                Check(!b.Lots.Any() && b.Journal.Count == 1, "skip intro, inspection and restricted tutorial, day " + day);
            }
            b = GiftDay(13);
            Settle(morning, () => Stock.Add("logo_checker"));
            Check(!b.Lots.Any(), "unrelated shutter activity is not a tutorial grant");

            b = GiftDay(15);
            Store.skipIntro = true;
            Store.welfare = Store.admirer = true;
            var ore = Stock.Add("common_ore", 2);
            Buy(ore, 18);
            Settle(morning, () =>
            {
                Settle(admirer, () => { ore.unitCount++; Stock.Add("cassette14d"); }, true);
                Settle(welfare, () => Stock.Add("food_stamp", value: 160), true);
            });
            Economy.Audit(b);
            Check(b.Journal.Count == 5 && b.Lots["pool/common_ore"].Net == 18 && b.Lots["pool/common_ore"].Qty == 3 &&
                KnownGift(b.Lots["pool/cassette14d"]) && KnownGift(b.Lots["pool/food_stamp"]) && b.Cash == 82 &&
                b.Journal.Count(e => e.Id.StartsWith("story.admirer.grant#")) == 2 &&
                b.Journal.Last().Id.StartsWith("story.welfare.grant#"),
                "Monday perk gifts and merged ore retain paid cost without a second shutter posting");
            b = GiftDay(22);
            Settle(welfare, () => Stock.Add("food_stamp"));
            Settle(admirer, () => Stock.Add("common_ore"));
            Store.welfare = true;
            Settle(welfare, () => { });
            Check(!b.Lots.Any(), "inactive perks or no stamp delivery create no gift");
            b = GiftDay(23);
            Store.welfare = true;
            Settle(welfare, () => Stock.Add("food_stamp"));
            Check(!b.Lots.Any(), "no welfare attribution outside the weekly visit");

            b = Start();
            Store.scratchersStartedTotal = 9;
            Settle(reward, () => Stock.Add("gamblers_coin"));
            Store.scratchersStartedTotal++;
            Settle(reward, () => Stock.Add("gamblers_coin"));
            Settle(reward, () => Store.isGamblersCoinRewardGiven = true);
            Settle(reward, () => Stock.Add("gamblers_coin"));
            Check(!b.Lots.Any(), "coin requires threshold, a new award flag and placement in the same call");
            b = Start();
            Store.scratchersStartedTotal = 10;
            Settle(reward, () => { Store.isGamblersCoinRewardGiven = true; Stock.Add("gamblers_coin"); }, true);
            Check(b.Journal.Count == 2 && KnownGift(b.Lots["pool/gamblers_coin"]), "coin received once at ten scratchers");

            const string inventor = "<CreateInventorIntro>b__42_5", junker = "<CreateRetiredJunkerIntro>b__39_0",
                cartel = "<CreateCartelIntro>b__1_0", cheng = "<WildGrandpaCheng>b__95_0",
                charity = "<CreateUpperLevelCharity>b__93_0";
            b = Start();
            Settle(inventor, () => { Stock.Add("energy_credit"); Stock.Add("flux_agent"); });
            Check(b.Lots.Count == 1 && KnownGift(b.Lots["pool/energy_credit"]), "no furnace supplies without a furnace");
            b = Start();
            Buy(Stock.Add("furnace"), 30);
            Settle(inventor, () =>
            {
                var cell = Tagged(Stock.Add("energy_credit"), PowerHelper.POWER_SOURCE_ITEM_TAG);
                cell.charge = 50;
                Stock.Add("ingot_book");
                Stock.Add("flux_agent", 2);
            });
            Settle(junker, () => { Stock.Add("module_extractor"); Stock.Add("welder"); });
            Settle(cartel, () => { Stock.Add("dream_cap", 4); Stock.Add("common_chemical"); });
            Settle(cheng, () => Stock.Add("scav_token"));
            Settle(charity, () => Stock.Add("bottled_water", 2));
            Economy.Audit(b);
            Check(b.Lots.Count == 11 && b.Lots["power/pool/energy_credit"].Qty == 50 &&
                b.Lots["pool/flux_agent"].Qty == 2 && b.Lots["pool/dream_cap"].Qty == 4 &&
                b.Lots["pool/bottled_water"].Qty == 2 && b.Journal.Count(e => e.Kind == Kind.Gift) == 10 &&
                b.Cash == 70 && b.Balance(A.Suspense) == 0 && b.Lots.Where(l => l.Key != "pool/furnace").All(l => KnownGift(l.Value)),
                "five visitor gifts include measured cell charge and actual delivery counts");

            b = Start();
            Settle(charity, () => Settle(charity, () => Stock.Add("galaxy_blend")));
            Check(b.Journal.Count == 2 && b.Lots["pool/galaxy_blend"].Qty == 1, "inner visitor grant takes precedence");
            Settle(charity, () => { Settle(charity, () => Stock.Add("galaxy_blend")); Stock.Add("galaxy_blend"); });
            Check(b.Journal.Last().Kind == Kind.Issue && b.Lots["pool/galaxy_blend"].Qty == 2,
                "conflicting nested delivery leaves residual quantity for reconciliation");
            b = Start();
            Settle(cheng, () => { Stock.Add("scav_token"); Store.playerCash++; });
            Check(b.Journal.Last().Kind == Kind.Issue && !b.Lots.Any() && b.Cash == 100,
                "unexpected cash never becomes gift income or inventory");
            b = Start();
            Settle(junker, () => { Stock.Add("welder"); Main.Current = new Book("switched", 1); });
            Check(b.Journal.Count == 1 && !Main.Current.Journal.Any(), "dialogue gift cannot span a book switch");
        }
    }
}
