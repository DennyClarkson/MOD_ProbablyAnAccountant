using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    partial class PlayerStore
    {
        internal CommissaryData commissaryData = new CommissaryData();
    }
    partial class EmporiumEntry
    {
        internal List<GameItem> GetAllAfterhourOwnedItems() => afterHours.Contents().ToList();
    }
    static class InsStampHelper
    {
        internal const string FOOD_STAMP_TAG = "FOOD_STAMP_TAG", STAMP_AMOUNT = "STAMP_AMOUNT";
    }
    class CommissaryItemData
    {
        internal int price, StockCount;
        internal string identifier;
    }
    class CommissaryData
    {
        internal int redeemedCredit;
        internal CommissaryItemData offer;
        internal CommissaryItemData GetItemData(string id) => offer?.identifier == id ? offer : null;
        public void BuyItem(string id) { }
    }

    static partial class AdapterTests
    {
        static CommissaryData Wallet => Store.commissaryData;

        static GameItem FoodStamp(int points, int paid)
        {
            var ticket = Stock.Add("food_stamp", value: points * 3 / 4, uniqueId: ++Store.currentUniqueId);
            ticket.tags[InsStampHelper.FOOD_STAMP_TAG] = 1;
            ticket.tags[InsStampHelper.STAMP_AMOUNT] = points;
            if (paid == 0) Main.Current.Gift(Main.Current.Id("story.welfare.grant"), Economy.Describe(ticket));
            else
            {
                Store.playerCash -= paid;
                Store.runStats.stockSpent += paid;
                Call(typeof(Economy), "Purchase", "Postfix", ticket, paid);
            }
            return ticket;
        }

        static void RedeemStamp(GameItem ticket) => Activate(ticket, () =>
        {
            Wallet.redeemedCredit += ticket.ReadTagInt(InsStampHelper.STAMP_AMOUNT);
            ticket.MoveTo(null);
        });

        static void StationOrder(string type, int price, Action receipt, int stock = 2)
        {
            var data = Wallet;
            data.offer = new CommissaryItemData { identifier = type, price = price, StockCount = stock };
            object[] args = { data, type, null };
            Call(typeof(Commissary), "Purchase", "Prefix", args);
            if (receipt != null)
            {
                data.offer.StockCount--;
                data.redeemedCredit -= price;
                receipt();
            }
            Call(typeof(Commissary), "Purchase", "Postfix", args[2]);
            Call(typeof(Commissary), "Purchase", "Postfix", args[2]);
        }

        static void CommissaryReplay()
        {
            const string key = Book.CommissaryKey, water = "water_ration", meat = "processed_meat",
                bandage = "bandage_item";
            GameItem Supply(string type) => EmporiumEntry.Instance.afterHours.Add(type, value: 99,
                uniqueId: ++Store.currentUniqueId);
            var b = Start();
            var paid = FoodStamp(40, 17);
            var free = FoodStamp(80, 0);
            RedeemStamp(paid);
            RedeemStamp(free);
            Check(b.Cash == 83 && b.Balance(A.Goods) == 0 && b.Balance(A.Prepaid) == 17 &&
                b.Lots[key].Qty == 120 && !b.Lots[key].Estimated && !b.Lots[key].Missing &&
                b.Journal.Count(e => e.Id.StartsWith("commissary.redeem#")) == 2,
                "paid and free stamps add face points at their actual costs after Expel, without destruction");
            int count = b.Journal.Count;
            b = Reload(b);
            Economy.Resume(b);
            Economy.Audit(b);
            StationOrder(water, 121, null);
            StationOrder(water, 30, null, 0);
            StationOrder(water, 30, null);
            Check(b.Journal.Count == count && b.CommissaryBalance == 120,
                "reload, audit, insufficient points, no stock and cancelled checkout leave credit intact");
            GameItem pack = null;
            StationOrder(water, 30, () => pack = Supply(water));
            Check(b.Lots[Economy.Key(pack)].Net == 4.25m && b.Lots[key].Net == 12.75m &&
                b.CommissaryBalance == 90 && b.Journal.Count == count + 1,
                "30 points move one quarter of net cost, duplicate postfix ignored");
            StationOrder(meat, 25, () => Supply(meat));
            StationOrder(meat, 25, () => Supply(meat));
            Check(b.Lots[key].Net == 5.67m && b.CommissaryBalance == 40,
                "two same-price purchases both settle at the remaining weighted average");
            GameItem stack = null;
            StationOrder(bandage, 8, () => { stack = Supply(bandage); stack.mayStackItemFunc = new object(); });
            for (int i = 0; i < 4; i++) StationOrder(bandage, 8, () => stack.unitCount++);
            Economy.Audit(b);
            b.Close(1, Store.playerCash, true);
            var report = new Report(b, 1, 1);
            Check(!b.Lots.ContainsKey(key) && b.Lots[Economy.Key(stack)].Qty == 5 &&
                b.Lots[Economy.Key(stack)].Net == 5.67m && report.Inventory == 17 &&
                report.Operating == -17 && report.Profit == 0 && report.Verified && report.BridgeCheck == 0,
                "synthetic stack gains one unit per order, last debit carries rounding and only stamps cost cash");

            b = Start();
            var fake = FoodStamp(80, 19);
            count = b.Journal.Count;
            Activate(fake, () => fake.unitValue = 8);
            Activate(fake, () => { });
            Economy.Audit(b);
            Check(b.Journal.Count == count && b.Balance(A.Goods) == 19 && b.CommissaryBalance == 0,
                "a revealed counterfeit remains stock, no refund or forfeiture");
            Store.playerCash += 6;
            Store.runStats.itemsSold++;
            Store.runStats.totalSales += 6;
            Call(typeof(Economy), "Sale", "Postfix", fake, 6, Client);
            fake.MoveTo(null);
            Check(b.Cash == 87 && b.Balance(A.Cost) == 19 && b.Balance(A.Sales) == -6 && b.Lots.Count == 0,
                "a regular sale of a physical stamp uses the settled cash and inventory cost");
            b = Start();
            paid = FoodStamp(40, 36);
            Economy.Audit(b);
            b.Close(1, Store.playerCash, true);
            RedeemStamp(paid);
            Check(b.Lots[key].Net == 30 && b.Lots[key].Estimated && b.Lots[key].Reserve == 0,
                "an impaired stamp transfers only its net cost when a later redemption is confirmed");

            b = Start();
            RedeemStamp(FoodStamp(40, 0));
            StationOrder(water, 30, () => pack = Supply(water));
            Check(KnownGift(b.Lots[key]) && KnownGift(b.Lots[Economy.Key(pack)]) && b.Cash == 100,
                "known free credit buys supplies at zero, no fallback to face or BASE");
            StationOrder(bandage, 8, () => { });
            Check(b.CommissaryBalance == 2 && b.Journal.Last().Missing,
                "even a failed delivery paid out of free points remains under review");

            b = Start();
            RedeemStamp(FoodStamp(40, 20));
            StationOrder(water, 30, () => { });
            Economy.Audit(b);
            Check(b.CommissaryBalance == 10 && b.Lots[key].Net == 5 && b.Balance(A.Suspense) == 15 &&
                b.Balance(A.Goods) == 0 && b.Cash == 80 && b.Journal.Last().Missing,
                "charged with no place to deliver, no fictitious inventory or cash payment");
            StationOrder(bandage, 8, () => { Supply(bandage); Supply(bandage); });
            Check(b.CommissaryBalance == 2 && b.Balance(A.Suspense) == 19 && b.Balance(A.Goods) == 0,
                "two competing receipts stay unmatched");
            b = Start();
            paid = FoodStamp(40, 20);
            Activate(paid, () => Wallet.redeemedCredit += 40);
            Check(b.Lots[key].Missing && b.Lots[key].Net == 0 && b.Balance(A.Goods) == 20 &&
                b.CommissaryBalance == 40, "credit without expulsion does not duplicate the ticket cost");
            b = Start();
            RedeemStamp(FoodStamp(40, 20));
            StationOrder(water, 30, () => b.Gift("nested", Economy.Describe(Supply(water))));
            Economy.Audit(b);
            Check(b.Balance(A.Suspense) == 15 && b.Balance(A.Goods) == 0 && b.Balance(A.Prepaid) == 5 &&
                b.Lots.Count == 2, "a nested receipt does not receive the same unit twice");
            StationOrder(bandage, 8, () => Wallet.redeemedCredit++);
            Check(b.CommissaryBalance == 3 && b.Balance(A.Suspense) == 18.5m &&
                b.Lots[key].Net == 1.5m, "mismatched checkout uses only the actual change to isolate prepaid cost");

            b = Start();
            Wallet.redeemedCredit = 23;
            Economy.Import(b);
            Check(b.Lots[key].Estimated && b.Balance(A.Prepaid) == 17.25m && b.Cash == 100 &&
                b.Journal.Single(e => e.Id.StartsWith("commissary.open#")).Kind == Kind.Opening,
                "fresh opening estimates existing points at genuine stamp BASE");
            b = Start();
            b.Close(1, 100);
            Wallet.redeemedCredit = 40;
            b = Reload(b);
            Economy.Resume(b);
            b = Reload(b);
            Economy.Resume(b);
            Economy.Audit(b);
            b.Close(2, 100);
            report = new Report(b, 2, 2);
            Check(new Report(b, 1, 1).Assets == 100 && report.Assets == 130 && report.Estimated &&
                report.Verified && report.Profit == 0 && report.Operating == 0 && report.BridgeCheck == 0 &&
                b.Journal.Count(e => e.Id.StartsWith("commissary.open#")) == 1,
                "upgrade admits existing points once without revising yesterday's seal");
            StationOrder(water, 30, () => pack = Supply(water));
            Check(b.Lots[Economy.Key(pack)].Estimated && b.Lots[Economy.Key(pack)].Net == 22.5m,
                "estimated opening cost propagates to supplies");
            Wallet.redeemedCredit = 0;
            Economy.Audit(b);
            Wallet.redeemedCredit = 40;
            b = Reload(b);
            Economy.Resume(b);
            Check(b.Lots[key].Missing && b.Lots[key].Net == 0 && b.Balance(A.Suspense) == 7.5m &&
                b.Balance(A.Capital) == -130, "a later unexplained balance is not a second legacy opening");

            b = Start();
            RedeemStamp(FoodStamp(40, 18));
            string checkpoint = Storage.Encode(b, null, null);
            StationOrder(water, 30, () => pack = Supply(water));
            pack.MoveTo(null);
            Wallet.redeemedCredit = 40;
            b = Main.Current = Storage.Decode(checkpoint, b.Run, null);
            Economy.Resume(b);
            StationOrder(bandage, 8, () => pack = Supply(bandage));
            Check(b.CommissaryBalance == 32 && b.Lots[key].Net == 14.4m && b.Lots.Count == 2 &&
                b.Lots[Economy.Key(pack)].Net == 3.6m, "rollback retains only the alternate checkout");
            StationOrder(water, 30, () => b = Start());
            Check(b.Journal.Count == 1 && b.Lots.Count == 0, "old checkout cannot settle in a new ledger");

            b = Start();
            RedeemStamp(FoodStamp(40, 20));
            b.ResumeAfterGap(4);
            Wallet.redeemedCredit = 15;
            b.Opening(A.Cash, Store.playerCash);
            Economy.Import(b);
            b = Reload(b);
            Economy.Resume(b);
            Check(b.CommissaryBalance == 15 && b.Lots[key].Estimated && b.Lots[key].Net == 11.25m &&
                b.Balance(A.Prepaid) == 11.25m, "a gap reimports the actual balance without the old cost pool");

            b = Start();
            Wallet.redeemedCredit = 40;
            ModHelper.Version = "unknown";
            try
            {
                Economy.Import(b);
                Economy.Resume(b);
                Economy.Audit(b);
                Check(!b.Lots.ContainsKey(key), "unverified builds never apply the stamp conversion estimate");
            }
            finally { ModHelper.Version = "1.0.1.5"; }
        }
    }
}
