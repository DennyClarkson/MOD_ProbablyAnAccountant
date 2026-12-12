using System;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;

namespace ProbablyAccountant
{
    internal static class ExtraEconomy
    {
        // These narrow settlement methods have a single cash leg. A quoted
        // fee, reward field or dialogue option alone never creates income.
        static int? BeginCash() => Economy.Capture<int?>("settlement", () => Economy.Cash);

        static void Receipt(string source, int? prior, A credit) => Economy.Observe(source, b =>
        {
            if (!prior.HasValue) return;
            decimal paid = (decimal)Economy.Cash - prior.Value;
            if (paid > 0) b.Post(b.Id(source), A.Cash, credit, paid, Flow.Operating);
            else if (paid < 0) b.Issue(b.Id(source + ".unexpected"));
        });

        [HarmonyPatch(typeof(AppraisalServiceHelper), nameof(AppraisalServiceHelper.GiveAppraisalFee))]
        static class Appraisal
        {
            static void Prefix(out int? __state) => __state = BeginCash();
            static void Postfix(int? __state) => Receipt("appraisal", __state, A.Sales);
        }

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.GrantWantedCaptureReward))]
        static class Report
        {
            static void Prefix(out int? __state) => __state = BeginCash();
            static void Postfix(int? __state) => Receipt("report.reward", __state, A.Other);
        }

        [HarmonyPatch(typeof(LouOperativeHelper), "PayReward")]
        static class CustomerReward
        {
            static void Prefix(out int? __state) => __state = BeginCash();
            static void Postfix(int? __state) => Receipt("customer.reward", __state, A.Other);
        }

        sealed class Quote
        {
            internal StoreClient Client;
            internal int Before, Fee;
        }

        // This branch debits cash inline without calling OnServicePaid. Require
        // both the completion flag transition and an exact fee reconciliation.
        [HarmonyPatch(typeof(NegociationUIManager), nameof(NegociationUIManager.OnOfferAcceptClick))]
        static class Information
        {
            static void Prefix(out Quote __state) => __state = Economy.Capture("information.start", () =>
            {
                var client = PlayerStore.Instance.currentClientInstance?.GetClientBlueprint();
                if (client == null || client.clientIntent != StoreClient.ClientIntent.INFORMATION_DEALER
                    || client.isBusinessComplete || !client.isIntroduced || client.serviceCost <= 0) return null;
                return new Quote { Client = client, Before = Economy.Cash, Fee = client.serviceCost };
            });
            static void Postfix(Quote __state) => Economy.Observe("information", b =>
            {
                if (__state == null || !__state.Client.isBusinessComplete) return;
                if (__state.Before - (decimal)Economy.Cash == __state.Fee)
                    b.Post(b.Id("information"), A.Expense, A.Cash, __state.Fee, Flow.Operating);
                else b.Issue(b.Id("information.mismatch"));
            });
        }

        sealed class Order
        {
            internal int Before;
            internal Dictionary<GameItem, Part[]> Goods;
        }

        [HarmonyPatch(typeof(StoreRequest), nameof(StoreRequest.FillRequest))]
        static class Delivery
        {
            static void Prefix(StoreRequest __instance, out Order __state) =>
                __state = Economy.Capture("request.start", () =>
                {
                    if (!PlayerStore.Instance.storeRequests.Contains(__instance)) return null;
                    return new Order {
                        Before = Economy.Cash,
                        Goods = Economy.Stock().ToDictionary(i => i, i => Economy.Components(i).ToArray())
                    };
                });

            static void Postfix(StoreRequest __instance, Order __state) => Economy.Observe("request", b =>
            {
                if (__state == null) return;
                var removed = __state.Goods.Keys.Except(Economy.Stock()).ToArray();
                decimal paid = (decimal)Economy.Cash - __state.Before;
                if (PlayerStore.Instance.storeRequests.Contains(__instance))
                {
                    if (removed.Length > 0 || paid != 0) b.Issue(b.Id("request.partial"));
                    return;
                }
                if (removed.Length < __instance.requiredItemCount || paid != __instance.creditReward || paid < 0)
                {
                    b.Issue(b.Id("request.mismatch"));
                    return;
                }
                b.Sell(b.Id("request.delivery"), paid, removed.SelectMany(i => __state.Goods[i]).ToArray());
            });
        }

        // Observe the personal effect inside the activation, then confirm that
        // the same owned item disappeared. Other doses and overnight meals
        // already have independent observers in Economy.
        sealed class ActionItem
        {
            internal GameItem Item;
            internal Part Part;
            internal Book Owner;
            internal Drink Drink;
            internal Commissary.Stamp Stamp;
            internal bool Personal, Nested;
        }
        static ActionItem activated;

        static ActionItem Snapshot(GameItem item)
        {
            if (item == null || !GeneralHelper.IsItemEffectivelyOwned(item)) return null;
            return new ActionItem { Item = item, Part = Economy.Describe(item) };
        }

        static bool Gone(ActionItem state) => state != null && state.Item is GameItemElement item
            && item.IsDestroyed() && item.parentInventory == null;

        sealed class Tickets
        {
            internal int Before;
            internal ActionItem[] Items;
        }

        static Tickets CaptureTickets(IEnumerable<GameItem> items) => new Tickets {
            Before = Economy.Cash,
            Items = items.Where(x => x != null && x.IsTag(LotteryHelper.LOTTERY_IS_WINNING_TAG))
                .Distinct().Select(Snapshot).Where(x => x != null).ToArray()
        };

        static void Redeem(Tickets tickets) => Economy.Observe("prize", b =>
        {
            if (tickets == null) return;
            var used = tickets.Items.Where(Gone).ToArray();
            decimal amount = (decimal)Economy.Cash - tickets.Before;
            if (used.Length == 0 && amount == 0) return;
            if (amount <= 0 || amount != used.Sum(t => (decimal)t.Item.unitValue))
            {
                b.Issue(b.Id("prize.mismatch"));
                return;
            }
            b.Post(b.Id("prize"), A.Cash, A.Other, amount, Flow.Operating);
            foreach (var t in used) b.Use(b.Id("prize.ticket"), t.Part, A.Other);
        });

        [HarmonyPatch(typeof(LotteryHelper), nameof(LotteryHelper.TryRedeemPrize))]
        static class SingleTicket
        {
            static void Prefix(GameItem __0, out Tickets __state) =>
                __state = Economy.Capture("prize.start", () => CaptureTickets(new[] { __0 }));
            static void Postfix(bool __result, Tickets __state) { if (__result) Redeem(__state); }
        }

        [HarmonyPatch(typeof(CommissaryUIManager), nameof(CommissaryUIManager.OnRedeemAllLottery))]
        static class MultipleTickets
        {
            static void Prefix(out Tickets __state) =>
                __state = Economy.Capture("prizes.start", () => CaptureTickets(EmporiumEntry.Instance.GetAllOwnedItems(false, true)));
            static void Postfix(Tickets __state) => Redeem(__state);
        }

        [HarmonyPatch(typeof(GameItem), nameof(GameItem.ActivateSlotItem))]
        static class Activation
        {
            static void Prefix(GameItem __instance, out ActionItem __state)
            {
                __state = null;
                if (activated != null) { activated.Nested = true; return; }
                activated = __state = Economy.Capture("personal.start", () =>
                {
                    var action = Snapshot(__instance);
                    if (action == null) return null;
                    action.Owner = Main.Current;
                    action.Drink = Drink.Before(__instance);
                    action.Stamp = Commissary.Before(__instance);
                    return action;
                });
            }
            static void Postfix(ActionItem __state) => Economy.Observe("personal.use", b =>
            {
                if (__state == null || __state.Nested || __state.Owner != b) return;
                if (__state.Stamp != null)
                {
                    __state.Stamp.Settle(b, __state.Item, __state.Part);
                    return;
                }
                if (!__state.Personal) return;
                if (__state.Drink != null)
                    __state.Drink.Settle(b, __state.Item, __state.Part);
                else if (Gone(__state))
                    b.Use(b.Id("personal.use"), __state.Part, A.Draw);
            });
            static void Finalizer(ActionItem __state)
            {
                if (ReferenceEquals(__state, activated)) activated = null;
            }
        }

        [HarmonyPatch(typeof(HealthData), nameof(HealthData.ConsumeAlcohol))]
        static class Alcohol
        {
            static void Postfix(HealthData __instance, int __0)
            {
                if (activated == null) return;
                activated.Personal = true;
                activated.Drink?.Consumed(__instance, __0);
            }
        }

        [HarmonyPatch(typeof(HealthData), nameof(HealthData.ConsumeNicotine))]
        static class Nicotine { static void Postfix() { if (activated != null) activated.Personal = true; } }

        [HarmonyPatch(typeof(HealthData), nameof(HealthData.RemoveOneRandomAddiction))]
        static class Synaprest { static void Postfix() { if (activated != null) activated.Personal = true; } }

        [HarmonyPatch(typeof(HealthData), nameof(HealthData.ConsumeNarcoticRelief), new[] { typeof(GameItem), typeof(int) })]
        static class Relief
        {
            static void Postfix(GameItem __0)
            {
                if (activated != null && activated.Item == __0) activated.Personal = true;
            }
        }

        [HarmonyPatch(typeof(StartingPerkContent), nameof(StartingPerkContent.TakeZeroChew))]
        static class Supplement
        {
            static void Prefix(GameItem __0, out ActionItem __state) =>
                __state = Economy.Capture("supplement.start", () => Snapshot(__0));
            static void Postfix(ActionItem __state) => Economy.Observe("supplement", b =>
            {
                if (__state == null) return;
                if (!Gone(__state)) __state.Part.Qty -= Economy.Quantity(__state.Item);
                if (__state.Part.Qty > 0) b.Use(b.Id("supplement"), __state.Part, A.Draw);
            });
        }

        static void Repair(ActionItem part) => Economy.Observe("repair", b =>
        {
            if (Gone(part)) b.Use(b.Id("repair"), part.Part, A.Expense);
        });

        [HarmonyPatch(typeof(HiddenStashHelper), nameof(HiddenStashHelper.Repair))]
        static class Stash
        {
            // UseUnitOn creates an owned but detached proxy. Only the
            // surrounding call can prove that a packed unit was consumed.
            static void Prefix(GameItem __1, out ActionItem __state) =>
                __state = Economy.Capture("stash.repair", () => __1?.parentInventory == null ? null : Snapshot(__1));
            static void Postfix(ActionItem __state) => Repair(__state);
        }

        [HarmonyPatch(typeof(AnimalCage), nameof(AnimalCage.Repair))]
        static class Cage
        {
            static void Prefix(GameItem __1, out ActionItem __state) =>
                __state = Economy.Capture("cage.repair", () => Snapshot(__1));
            static void Postfix(ActionItem __state) => Repair(__state);
        }

        static ActionItem Material(GameItem item) =>
            Economy.Capture("upgrade.start", () => Snapshot(item));

        static void Capitalize(GameItem target, ActionItem input, bool vendingCore = false) => Economy.Observe("upgrade", b =>
        {
            // Tinkerer can retain the material. A successful button press
            // without an actual consumption is not an additional asset cost.
            if (!Gone(input)) return;
            // Both vending upgrades receive the core. Only its host carries the equipment cost.
            var machine = vendingCore ? Economy.Host(target) : target;
            if (machine == null || (vendingCore && target.identifier != machine.identifier + "_core"))
            {
                b.Issue(b.Id("upgrade.unmatched"), target == null ? "" : Economy.Key(target));
                return;
            }
            var key = Economy.Key(machine);
            if (GeneralHelper.IsItemEffectivelyOwned(machine) && b.Lots.TryGetValue(key, out var asset)
                && asset.Account == A.Equipment && asset.Qty == 1 && input.Part.Key != key)
                b.Upgrade(b.Id("upgrade"), input.Part, key);
            else b.Issue(b.Id("upgrade.unmatched"), key);
        });

        [HarmonyPatch(typeof(MachineFridge), nameof(MachineFridge.UpgradeStorage))]
        static class MachineFridgeUpgradeStorage
        {
            static void Prefix(GameItem __1, out ActionItem __state) => __state = Material(__1);
            static void Postfix(GameItem __0, ActionItem __state) => Capitalize(__0, __state);
        }

        [HarmonyPatch(typeof(MachineFridge), nameof(MachineFridge.UpgradePowerEfficiency))]
        static class MachineFridgeUpgradePowerEfficiency
        {
            static void Prefix(GameItem __1, out ActionItem __state) => __state = Material(__1);
            static void Postfix(GameItem __0, ActionItem __state) => Capitalize(__0, __state);
        }

        [HarmonyPatch(typeof(MachineBottlePrinter), nameof(MachineBottlePrinter.UpgradePrinter))]
        static class MachineBottlePrinterUpgradePrinter
        {
            static void Prefix(GameItem __1, out ActionItem __state) => __state = Material(__1);
            static void Postfix(GameItem __0, ActionItem __state) => Capitalize(__0, __state);
        }

        [HarmonyPatch(typeof(MachineRAS), nameof(MachineRAS.UpgradeWidth))]
        static class MachineRASUpgradeWidth
        {
            static void Prefix(GameItem __1, out ActionItem __state) => __state = Material(__1);
            static void Postfix(GameItem __0, ActionItem __state) => Capitalize(__0, __state);
        }

        [HarmonyPatch(typeof(MachineRAS), nameof(MachineRAS.UpgradeHeight))]
        static class MachineRASUpgradeHeight
        {
            static void Prefix(GameItem __1, out ActionItem __state) => __state = Material(__1);
            static void Postfix(GameItem __0, ActionItem __state) => Capitalize(__0, __state);
        }

        [HarmonyPatch(typeof(MachineRAS), nameof(MachineRAS.UpgradePowerEfficiency))]
        static class MachineRASUpgradePowerEfficiency
        {
            static void Prefix(GameItem __1, out ActionItem __state) => __state = Material(__1);
            static void Postfix(GameItem __0, ActionItem __state) => Capitalize(__0, __state);
        }

        [HarmonyPatch(typeof(ReactorHelper), nameof(ReactorHelper.Upgrade))]
        static class ReactorHelperUpgrade
        {
            static void Prefix(GameItem __1, out ActionItem __state) => __state = Material(__1);
            static void Postfix(GameItem __0, ActionItem __state) => Capitalize(__0, __state);
        }

        [HarmonyPatch(typeof(VendingMachineHelper), nameof(VendingMachineHelper.UpgradeCapacity))]
        static class VendingMachineHelperUpgradeCapacity
        {
            static void Prefix(GameItem __1, out ActionItem __state) => __state = Material(__1);
            static void Postfix(GameItem __0, ActionItem __state) => Capitalize(__0, __state, vendingCore: true);
        }

        [HarmonyPatch(typeof(VendingMachineHelper), nameof(VendingMachineHelper.UpgradeAttractiveness))]
        static class VendingMachineHelperUpgradeAttractiveness
        {
            static void Prefix(GameItem __1, out ActionItem __state) => __state = Material(__1);
            static void Postfix(GameItem __0, ActionItem __state) => Capitalize(__0, __state, vendingCore: true);
        }

        [HarmonyPatch(typeof(WaterTankHelper), nameof(WaterTankHelper.Upgrade))]
        static class WaterTankHelperUpgrade
        {
            static void Prefix(GameItem __1, out ActionItem __state) => __state = Material(__1);
            static void Postfix(GameItem __0, ActionItem __state) => Capitalize(__0, __state);
        }

        [HarmonyPatch(typeof(HusbandryHelper), nameof(HusbandryHelper.UpgradeVacuumRobot))]
        static class HusbandryHelperUpgradeVacuumRobot
        {
            static void Prefix(GameItem __1, out ActionItem __state) => __state = Material(__1);
            static void Postfix(GameItem __0, ActionItem __state) => Capitalize(__0, __state);
        }

        [HarmonyPatch(typeof(AnimalCage), nameof(AnimalCage.UpgradeSize))]
        static class AnimalCageUpgradeSize
        {
            static void Prefix(GameItem __1, out ActionItem __state) => __state = Material(__1);
            static void Postfix(GameItem __0, ActionItem __state) => Capitalize(__0, __state);
        }

        sealed class Water
        {
            internal GameItem Source;
            internal int Volume, Till;
            internal decimal Liquid, Total;
            internal Book Owner;
            internal string Key;
            internal bool Done;
        }

        // Revenue and subsequent collection are already recorded by Economy.
        // Only the cost of liquid drawn from the identified source is released.
        [HarmonyPatch(typeof(VendingFountainHelper), nameof(VendingFountainHelper.SimulateWaterSale))]
        static class Fountain
        {
            static void Prefix(GameSlotInventory __2, GameItem __3, out Water __state) =>
                __state = Economy.Capture("fountain.start", () =>
                {
                    var water = VendingFountainHelper.GetWaterSource(__2);
                    if (water == null || !GeneralHelper.IsItemEffectivelyOwned(water)) return null;
                    return new Water {
                        Source = water, Volume = WaterHelper.GetCurrentCapacityUL(water),
                        Owner = Main.Current, Key = Economy.Key(water),
                        Liquid = water.IsTag(WineHelper.WINE_CONTAINER_TAG) ? 0 : water.unitValue,
                        Total = Economy.Describe(water).Weight,
                        Till = __3.ReadTagInt("VENDING_CASH")
                    };
                });
            static void Postfix(GameItem __3, Water __state) => Economy.Observe("fountain.cost", b =>
            {
                if (__state == null || __state.Done || __state.Owner != b || __3.ReadTagInt("VENDING_CASH") <= __state.Till) return;
                __state.Done = true;
                string key = Economy.Key(__state.Source);
                int used = __state.Volume - WaterHelper.GetCurrentCapacityUL(__state.Source);
                decimal? share = b.LiquidShare(key, __state.Liquid, __state.Total, out _);
                if (used <= 0 || used > __state.Volume || !share.HasValue || key != __state.Key
                    || !b.Lots.TryGetValue(key, out var lot) || lot.Qty != 1
                    || (lot.Account != A.Goods && lot.Account != A.Raw))
                {
                    b.Issue(b.Id("fountain.unmatched"), key);
                    return;
                }
                if (share.Value > 0) b.Portion(b.Id("fountain.cost"), key, share.Value * used / __state.Volume);
            });
        }
    }
}
