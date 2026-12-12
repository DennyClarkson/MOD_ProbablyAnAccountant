using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace ProbablyAccountant
{
    internal static class Commissary
    {
        static CommissaryData Data => ModHelper.GetGameVersion() == "1.0.1.5"
            ? PlayerStore.Instance?.commissaryData : null;

        internal static void Open(Book b, bool resume)
        {
            var data = Data;
            if (data != null) b.OpenCommissary(data.redeemedCredit, resume);
        }

        internal static void Audit(Book b)
        {
            var data = Data;
            if (data != null) b.ReviewCommissary(data.redeemedCredit);
        }

        static void Mismatch(Book b, int actual, string key)
        {
            b.Issue(b.Id("commissary.mismatch"), key);
            b.ReviewCommissary(actual);
        }

        // RedeemAllStampInInventory calls ActivateSlotItem once per stamp.
        // There is no separate settlement for the batch or the UI button.
        internal static Stamp Before(GameItem item)
        {
            if (item.identifier != "food_stamp" || !item.IsTag(InsStampHelper.FOOD_STAMP_TAG)
                || item.parentInventory?.childItems.Contains(item) != true) return null;
            var data = Data;
            return data == null ? null : new Stamp {
                Wallet = data, Origin = item.parentInventory, Credit = data.redeemedCredit,
                Cash = Economy.Cash, Face = item.ReadTagInt(InsStampHelper.STAMP_AMOUNT),
                Entries = Main.Current.Journal.Count
            };
        }

        internal sealed class Stamp
        {
            internal CommissaryData Wallet;
            internal GameInventory Origin;
            internal int Credit, Cash, Face, Entries;

            internal void Settle(Book b, GameItem item, Part ticket)
            {
                if (Wallet == null || Wallet != Data) return;
                int actual = Wallet.redeemedCredit;
                Wallet = null;
                // Invalid stamps stay in inventory. Expel on success does not
                // destroy the object and may leave its ownership tag intact.
                bool removed = item.parentInventory == null && !Origin.childItems.Contains(item);
                if (!removed && actual == Credit) return;
                if (!removed || Face <= 0 || ticket.Qty != 1 || ticket.Account != A.Goods
                    || (long)actual - Credit != Face || Economy.Cash != Cash
                    || b.CommissaryBalance != Credit || b.Journal.Count != Entries)
                {
                    Mismatch(b, actual, ticket.Key);
                    return;
                }
                b.Move(b.Id("commissary.redeem"), ticket, Book.CommissaryPoints(Face));
            }
        }

        [HarmonyPatch(typeof(CommissaryData), nameof(CommissaryData.BuyItem))]
        static class Purchase
        {
            sealed class Order
            {
                internal Book Owner;
                internal CommissaryData Wallet;
                internal CommissaryItemData Offer;
                internal int Credit, Cash, Price, Stock, LastId, Entries;
                internal string Type;
                internal Dictionary<GameItem, int> Before;
            }

            static Dictionary<GameItem, int> Units(string type) =>
                EmporiumEntry.Instance.GetAllAfterhourOwnedItems()
                    .Where(i => i != null && i.identifier == type && i.parentInventory != null
                        && GeneralHelper.IsItemEffectivelyOwned(i))
                    .Distinct().ToDictionary(i => i, i => i.unitCount);

            static void Prefix(CommissaryData __instance, string __0, out Order __state) =>
                __state = Economy.Capture("commissary.start", () =>
                {
                    if (__instance != Data) return null;
                    var offer = __instance.GetItemData(__0);
                    if (offer == null || offer.StockCount <= 0 || offer.price <= 0
                        || offer.price > __instance.redeemedCredit) return null;
                    return new Order {
                        Owner = Main.Current, Wallet = __instance, Offer = offer, Type = __0,
                        Credit = __instance.redeemedCredit, Cash = Economy.Cash,
                        Price = offer.price, Stock = offer.StockCount,
                        LastId = PlayerStore.Instance.currentUniqueId, Before = Units(__0),
                        Entries = Main.Current.Journal.Count
                    };
                });

            static Part Delivery(Order order)
            {
                // TryAddToAfterhourInv discards the result of TryAccept.
                // Prove one new unit, including a merge into a previous stack.
                var after = Units(order.Type);
                if (order.Before.Keys.Any(i => !after.ContainsKey(i))) return null;
                Part receipt = null;
                foreach (var pair in after)
                {
                    var item = pair.Key;
                    bool existed = order.Before.TryGetValue(item, out int prior);
                    if (existed && pair.Value == prior) continue;
                    if (receipt != null || pair.Value - prior != 1 || pair.Value <= 0
                        || item is GameItemElement element && element.IsDestroyed()) return null;
                    if (existed ? item.mayStackItemFunc == null :
                        item.uniqueId <= order.LastId || item.uniqueId > PlayerStore.Instance.currentUniqueId)
                        return null;
                    receipt = Economy.Describe(item);
                    if (receipt.Account != A.Goods || receipt.Qty != pair.Value) return null;
                    receipt.Qty = 1;
                }
                return receipt;
            }

            static void Postfix(Order __state) => Economy.Observe("commissary.buy", b =>
            {
                if (__state == null || __state.Owner != b || __state.Wallet != Data) return;
                __state.Owner = null;
                int actual = __state.Wallet.redeemedCredit;
                if (actual == __state.Credit && __state.Offer.StockCount == __state.Stock) return;
                var received = Delivery(__state);
                // Neither original path posts another transaction. A nested
                // observer may already have priced this receipt or stamp.
                if (received == null || b.Journal.Count != __state.Entries
                    || actual != __state.Credit - __state.Price
                    || __state.Offer.StockCount != __state.Stock - 1 || Economy.Cash != __state.Cash
                    || b.CommissaryBalance != __state.Credit)
                {
                    Mismatch(b, actual, Book.CommissaryKey);
                    return;
                }
                b.Move(b.Id("commissary.buy"), Book.CommissaryPoints(__state.Price), received);
            });
        }
    }
}
