using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ProbablyAccountant
{
    internal static class Consumption
    {
        // Discovery adds the stash itself during scavenging. Its contents
        // arrive later, when the window is opened for the first time.
        [HarmonyPatch(typeof(HiddenStashHelper), "OnOpened")]
        static class StashLoot
        {
            sealed class Opening
            {
                internal Book Owner;
                internal GameInventory Inventory;
                internal int LastId;
                internal HashSet<GameItem> Existing;
            }

            static void Prefix(GameItem __0, out Opening __state) =>
                __state = Economy.Capture("stash.start", () =>
                {
                    if (!HiddenStashHelper.IsStash(__0) || __0.IsTag(HiddenStashHelper.LOOTED_TAG)
                        || !GeneralHelper.IsItemEffectivelyOwned(__0)
                        || !(__0.contentWindow?.child is GameInventory inventory)) return null;
                    return new Opening {
                        Owner = Main.Current, Inventory = inventory, LastId = PlayerStore.Instance.currentUniqueId,
                        Existing = new HashSet<GameItem>(inventory.childItems)
                    };
                });

            static bool Expected(string type) => type == HiddenStashHelper.LOOT_CELL_ID
                || type == HiddenStashHelper.LOOT_FOOD_ID || type == HiddenStashHelper.LOOT_WATER_ID
                || type == "module_programmer";

            static void Postfix(GameItem __0, Opening __state) => Economy.Observe("stash.gift", b =>
            {
                if (__state == null || __state.Owner != b || !__0.IsTag(HiddenStashHelper.LOOTED_TAG)
                    || __0.contentWindow?.child != __state.Inventory) return;
                int last = PlayerStore.Instance.currentUniqueId;
                // Unplaced loot can be destroyed even though the looted tag
                // was set. Only count fresh, individually identifiable contents.
                var added = __state.Inventory.childItems.Except(__state.Existing).ToArray();
                foreach (var item in added)
                {
                    if (!Expected(item.identifier) || item.uniqueId <= __state.LastId || item.uniqueId > last
                        || item.parentInventory != __state.Inventory || item.mayStackItemFunc != null
                        || item is GameItemElement element && element.IsDestroyed()
                        || !GeneralHelper.IsItemEffectivelyOwned(item)
                        || added.Count(i => i.identifier == item.identifier || i.uniqueId == item.uniqueId) != 1
                        || !b.NewGift("stash.gift/" + Economy.Key(item), Economy.Components(item).ToArray()))
                        b.Issue(b.Id("stash.unmatched"), Economy.Key(item));
                }
            });
        }

        // The game builds the refusal first and adds the conditional refund
        // choice later. Follow those exact objects without changing delegates.
        static readonly ConditionalWeakTable<Dialogue, Claim> decisions = new ConditionalWeakTable<Dialogue, Claim>();
        static readonly ConditionalWeakTable<Dialogue, Claim> settlements = new ConditionalWeakTable<Dialogue, Claim>();

        sealed class Claim
        {
            internal string Item;
            internal decimal Sales, Total;
        }

        [HarmonyPatch(typeof(StoreClientListSpec), nameof(StoreClientListSpec.CreateChemicalFeedbackClient))]
        static class Feedback
        {
            static void Postfix(SoldItem __0, List<SoldItem> __1, List<string> __2,
                bool __3, StoreClient __result) => Economy.Observe("feedback", b =>
            {
                if (__result?.identifier != "chemical_feedback_client" || __0 == null || __0.soldPrice < 0) return;
                Dialogue decision = __result.mainDialogue;
                for (int i = 0; i <= __2.Count; i++) decision = decision?.nextDialogue;
                if (decision?.choices?.Count != 1) return;

                // Match the game's single-precision sum and one final truncation.
                float related = 0;
                foreach (var other in __1)
                {
                    if (ReferenceEquals(other, __0)) continue;
                    if (other == null || other.soldPrice < 0) return;
                    related += other.soldPrice * StoreClientListSpec.GetRelatedItemMultipler(other.feedbackLevel);
                }
                decimal price = __0.soldPrice;
                decimal day = Math.Min(StoreStation.Instance.dayCounter, 55);
                decimal demand = __3 ? Math.Max(2 * price, 50 + day) : Math.Max(price, 25 + day);
                decisions.Add(decision, new Claim {
                    Item = "item/" + __0.itemUniqueId + "/" + __0.itemId,
                    Sales = price + (int)related, Total = demand + (int)related
                });
            });
        }

        [HarmonyPatch(typeof(Dialogue), nameof(Dialogue.AddChoice))]
        static class Accept
        {
            static void Postfix(Dialogue __instance, Dialogue __3, Func<bool> __5)
            {
                if (__5 == null || !decisions.TryGetValue(__instance, out var claim)) return;
                Economy.Observe("feedback.choice", b =>
                {
                    var end = __3?.nextDialogue?.nextDialogue;
                    if (end?.endAction == null || __instance.choices.Count != 2
                        || !ReferenceEquals(__instance.choices[1].Item2, __3)) return;
                    settlements.Add(end, claim);
                    decisions.Remove(__instance);
                });
            }
        }

        [HarmonyPatch(typeof(Dialogue), nameof(Dialogue.ExecuteEndAction))]
        static class Refund
        {
            static void Prefix(Dialogue __instance, out int? __state)
            {
                __state = null;
                if (!__instance.isEndActionExecuted && __instance.endAction != null
                    && settlements.TryGetValue(__instance, out _))
                    __state = Economy.Capture<int?>("refund.start", () => Economy.Cash);
            }

            static void Postfix(Dialogue __instance, int? __state)
            {
                if (!__state.HasValue || !__instance.isEndActionExecuted
                    || !settlements.TryGetValue(__instance, out var claim)) return;
                settlements.Remove(__instance);
                Economy.Observe("refund", b =>
                {
                    decimal paid = __state.Value - (decimal)Economy.Cash;
                    if (paid <= 0 || paid != claim.Total || claim.Sales < 0 || claim.Sales > paid)
                    {
                        b.Issue(b.Id("refund.mismatch"), claim.Item);
                        return;
                    }
                    // No merchandise is returned by this dialogue.
                    if (claim.Sales > 0)
                        b.Post(b.Id("refund"), A.Sales, A.Cash, claim.Sales, Flow.Operating, claim.Item);
                    if (paid > claim.Sales)
                        b.Post(b.Id("compensation"), A.Expense, A.Cash, paid - claim.Sales, Flow.Operating, claim.Item);
                });
            }
        }
    }
}
