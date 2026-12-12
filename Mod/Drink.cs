using System;
using System.Linq;

namespace ProbablyAccountant
{
    // Only the two returnable bottles need special handling. Other personal
    // consumables still require destruction in ExtraEconomy.Activation.
    internal sealed class Drink
    {
        GameInventory origin;
        HealthData player;
        bool beer, confirmed;
        int priorId, level, effects;

        internal static Drink Before(GameItem item)
        {
            bool beer = item.identifier == "red_beer" && item.IsTag(FoodItemDirectory.RED_IMP_BEER_TAG);
            if (!beer && !item.IsTag(WineHelper.WINE_CONTAINER_TAG)) return null;
            var store = PlayerStore.Instance;
            return new Drink {
                beer = beer, player = store.healthData, priorId = store.currentUniqueId,
                origin = item.parentInventory?.childItems.Contains(item) == true ? item.parentInventory : null,
                level = beer || item.ReadTagInt(WineHelper.WINE_CONTAINER_STATE) == 2
                    ? item.ReadTagInt(ConsumableHelper.ALCOHOL_VALUE) : 0
            };
        }

        internal void Consumed(HealthData health, int amount)
        {
            effects++;
            confirmed = health != null && ReferenceEquals(health, player) && amount > 0 && amount == level;
        }

        GameItem Bottle(GameItem item)
        {
            if (origin == null || item.uniqueId <= 0 || item.uniqueId > priorId || item.mayStackItemFunc != null)
                return null;
            if (!beer)
            {
                // Use non-creating tag reads. Emptying or pouring without a
                // personal alcohol effect does not reach this branch.
                if (item.parentInventory != origin || !origin.childItems.Contains(item)
                    || !item.IsTag(WineHelper.WINE_CONTAINER_TAG) || !item.IsTag(WineHelper.WINE_CONTAINER_STATE)
                    || item.ReadTagInt(WineHelper.WINE_CONTAINER_STATE) != 0
                    || item.ReadTagInt(ConsumableHelper.ALCOHOL_VALUE) != 0) return null;
                return item;
            }

            // Expel leaves the beer object alive. The replacement can spill
            // into another owned inventory. Never match a relocated old bottle.
            int last = PlayerStore.Instance.currentUniqueId;
            if (item.parentInventory != null || last <= priorId) return null;
            var stock = origin.childItems.Concat(Economy.Stock()).Distinct().ToArray();
            if (stock.Any(i => i.uniqueId == item.uniqueId)) return null;
            var added = stock.Where(i => i.identifier == "empty_beer_bottle"
                && i.uniqueId > priorId && i.uniqueId <= last).ToArray();
            return added.Length == 1 ? added[0] : null;
        }

        internal void Settle(Book b, GameItem item, Part full)
        {
            if (effects == 0) return;
            var bottle = effects == 1 && confirmed ? Bottle(item) : null;
            effects = 0;
            if (bottle == null || bottle.parentInventory == null || bottle.mayStackItemFunc != null
                || (bottle is GameItemElement element && element.IsDestroyed())
                || !GeneralHelper.IsItemEffectivelyOwned(bottle) || Economy.Key(item) != full.Key
                || !b.Drink(b.Id("personal.drink"), full, Economy.Describe(bottle)))
                b.Issue(b.Id("personal.drink.unmatched"), full.Key);
        }
    }
}
