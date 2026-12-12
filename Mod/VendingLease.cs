using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace ProbablyAccountant
{
    internal static class VendingLease
    {
        const string Machine = "vending_machine", Fountain = "vending_fountain";

        sealed class Delivery
        {
            internal string Item;
            internal int Before;
            internal List<GameItem> Stock;
        }

        static GameItem Installed(string item) => item == Machine
            ? EmporiumEntry.Instance.vendingMachineElement?.childItem
            : EmporiumEntry.Instance.vendingFountainElement?.childItem;

        static bool Unlocked(string item) => item == Machine
            ? PlayerStore.Instance.isVendingMachineUnlocked : PlayerStore.Instance.isVendingFountainUnlocked;

        static Delivery Snapshot(string item)
        {
            if (Unlocked(item) || Installed(item) != null) return null;
            return new Delivery { Item = item, Before = Economy.Cash, Stock = Economy.Stock() };
        }

        static void Receive(Book b, Delivery delivery, int cash, string source)
        {
            var item = delivery.Item;
            var machine = Installed(item);
            var added = Economy.Stock().Except(delivery.Stock).ToList();
            if (!Unlocked(item) || machine == null || machine.identifier != item || !added.Contains(machine)
                || !machine.IsGameItemType(TypeHelper.MACHINE) || Economy.Quantity(machine) != 1)
            {
                b.Issue(b.Id(source + ".undelivered"), item);
                return;
            }
            // The built-in core is a separate inventory object with no
            // separate price. Never allocate any of the payment to it.
            var body = Economy.Describe(machine);
            if (cash > 0) b.Buy(b.Id(source), cash, body);
            else b.Gift(b.Id(source), body);
            foreach (var core in machine.FindAllChildItems().Distinct())
                if (core != null && core.identifier == item + "_core" && added.Contains(core))
                    b.Gift(b.Id(source + ".core"), Economy.Describe(core));
        }

        // These one-time unlock actions offer stock at the back counter.
        // Supplier cards and the exchange directive are zero-value memoranda.
        // Vending installations have their own settlement above.
        static readonly HashSet<string> KitUpgrades = new HashSet<string> {
            "WINEMAKER", "RETIRED_FARMER", "RETIRED_RANCHER", "RETIRED_CHEMIST", "WATER_TRADER",
            "RUINED_MACHINE1", "COUNTERFEIT_SPOTTING", "AQUACULTURE", "AQUACULTURE_II", "PLANT_DNA",
            "GUN_PERMIT_I", "GUN_PERMIT_III", "RETIRED_GUNSMITH", "AMMO_RELOADING"
        };

        sealed class Kit
        {
            // A stack can absorb the offered item and destroy the original
            // object. Freeze quantities before placement, including children.
            readonly HashSet<GameItem> seen = new HashSet<GameItem>(Economy.Stock());
            readonly Dictionary<string, (decimal Owned, decimal Booked)> before;
            readonly Dictionary<string, decimal> offered = new Dictionary<string, decimal>();
            internal bool Closed;

            static decimal Booked(Book b, string key) => b.Lots.TryGetValue(key, out var lot) ? lot.Qty : 0;

            internal Kit(Book b)
            {
                before = seen.SelectMany(Economy.Components).GroupBy(p => p.Key)
                    .ToDictionary(g => g.Key, g => (g.Sum(p => p.Qty), Booked(b, g.Key)));
            }

            internal void Offer(GraphNodeStorage target, GameItem item)
            {
                Economy.Observe("network", b =>
                {
                    if (target == null || !ReferenceEquals(target, EmporiumEntry.Instance.backInvinvElement)
                        || item == null || seen.Contains(item) || item.IsTag("BOUGHT_PRICE_TAG")) return;
                    foreach (var piece in new[] { item }.Concat(item.FindAllChildItems()))
                    {
                        if (piece == null || !seen.Add(piece) || piece.IsTag("BOUGHT_PRICE_TAG")) continue;
                        foreach (var part in Economy.Components(piece))
                        {
                            offered.TryGetValue(part.Key, out decimal count);
                            offered[part.Key] = count + part.Qty;
                        }
                    }
                });
            }

            internal void Receive(Book b)
            {
                if (offered.Count == 0) return;
                foreach (var group in Economy.Stock().SelectMany(Economy.Components).GroupBy(p => p.Key))
                {
                    if (!offered.TryGetValue(group.Key, out decimal limit)) continue;
                    before.TryGetValue(group.Key, out var previous);
                    // A pre-existing discrepancy must not hide a nested receipt.
                    decimal booked = Booked(b, group.Key);
                    decimal nested = Math.Max(0, booked - previous.Booked);
                    decimal accounted = Math.Max(previous.Owned + nested, booked);
                    decimal increase = Math.Min(limit, group.Sum(p => p.Qty) - accounted);
                    if (increase <= 0) continue;
                    var part = group.First();
                    part.Qty = increase;
                    b.Gift(b.Id("network.grant"), part);
                }
            }
        }

        [HarmonyPatch(typeof(GraphUtils), nameof(GraphUtils.EmporiumTryAdd),
            new[] { typeof(GraphNodeStorage), typeof(GameItem) })]
        static class CounterOffer
        {
            static void Prefix(GraphNodeStorage __0, GameItem __1)
            {
                var kit = active?.Kit;
                if (kit == null || kit.Closed || active.Invalid || active.Owner != Main.Current) return;
                kit.Offer(__0, __1);
            }
        }

        // Scope the stats callback to the actual purchase. New-game perks and
        // other callers of Unlock do not pay for a Wild purchase.
        sealed class Purchase
        {
            internal Purchase Parent;
            internal Book Owner;
            internal decimal Posted;
            internal int Before;
            internal int? Paid;
            internal bool Invalid, Device;
            internal NetworkUpgrade Upgrade;
            internal Kit Kit;
            internal Delivery Delivery;
        }
        static Purchase active;
        static Purchase Begin()
        {
            var scope = Economy.Capture("network.start", () =>
                new Purchase { Parent = active, Owner = Main.Current, Posted = Main.Current.Cash, Before = Economy.Cash });
            if (scope != null) active = scope;
            return scope;
        }
        static void Leave(Purchase scope)
        {
            if (scope != null && scope == active) active = scope.Parent;
        }

        internal static void NetworkPaid(Book b, int value)
        {
            if (active == null)
            {
                if (value != 0) b.Issue(b.Id("network.unmatched"));
                return;
            }
            if (active.Owner != b || active.Paid.HasValue || value < 0 || active.Before - (decimal)Economy.Cash != value)
                active.Invalid = true;
            active.Paid = value;
        }

        [HarmonyPatch(typeof(NetworkUpgrade), nameof(NetworkUpgrade.Unlock))]
        static class Identify
        {
            static void Prefix(NetworkUpgrade __instance)
            {
                var scope = active;
                if (scope == null || !scope.Paid.HasValue || scope.Invalid || scope.Owner != Main.Current) return;
                if (scope.Upgrade != null) { scope.Invalid = true; return; }
                Economy.Observe("network.identify", b =>
                {
                    var id = __instance.id;
                    if (string.IsNullOrEmpty(id) || !PlayerStore.Instance.networkUpgrade.TryGetValue(id, out var upgrade)
                        || !ReferenceEquals(upgrade, __instance)) return;
                    scope.Upgrade = upgrade;
                    if (KitUpgrades.Contains(id))
                    {
                        if (upgrade.IsUnlocked()) scope.Invalid = true;
                        else scope.Kit = new Kit(b);
                        return;
                    }
                    if (id != "VENDING_MACHINE" && id != "VENDING_FOUNTAIN") return;
                    scope.Device = true;
                    scope.Delivery = Snapshot(id == "VENDING_MACHINE" ? Machine : Fountain);
                });
            }

            static void Postfix(NetworkUpgrade __instance)
            {
                if (active?.Kit != null && ReferenceEquals(active.Upgrade, __instance)) active.Kit.Closed = true;
            }
        }

        static void Complete(Purchase scope)
        {
            if (scope == null || scope != active) return;
            Leave(scope);
            if (!scope.Paid.HasValue || scope.Owner != Main.Current) return;
            Economy.Observe("network", b =>
            {
                int cash = scope.Paid.Value;
                if (scope.Invalid || scope.Upgrade == null || (scope.Device && scope.Delivery == null)
                    || scope.Before - (decimal)Economy.Cash != cash || b.Cash != scope.Posted
                    || (scope.Kit != null && (!scope.Kit.Closed || !scope.Upgrade.IsUnlocked())))
                    b.Issue(b.Id("network.mismatch"));
                else if (scope.Device) Receive(b, scope.Delivery, cash, "network.device");
                else
                {
                    if (cash > 0) b.Post(b.Id("network"), A.Expense, A.Cash, cash, Flow.Operating);
                    scope.Kit?.Receive(b);
                }
            });
        }

        [HarmonyPatch(typeof(WildNetworkUI), "OnUseClicked")]
        static class Wild
        {
            static void Prefix(out Purchase __state) => __state = Begin();
            static void Postfix(Purchase __state) => Complete(__state);
            static void Finalizer(Purchase __state) => Leave(__state);
        }

        [HarmonyPatch(typeof(WildUIManager), nameof(WildUIManager.OnUnlockClicked))]
        static class Legacy
        {
            static void Prefix(out Purchase __state) => __state = Begin();
            static void Postfix(Purchase __state) => Complete(__state);
            static void Finalizer(Purchase __state) => Leave(__state);
        }

        // The landlord increases future rent after the helper returns.
        // No initial cash payment and no separate fee at this point.
        static Delivery Landlord(string item) => active == null
            ? Economy.Capture("lease.start", () =>
                PlayerStore.Instance.currentClientInstance?.GetClientBlueprint()?.identifier == "landlordVending"
                    ? Snapshot(item) : null)
            : null;

        static void Lease(Delivery delivery)
        {
            if (delivery == null) return;
            Economy.Observe("lease", b =>
            {
                if (delivery.Before == Economy.Cash) Receive(b, delivery, 0, "lease.device");
                else b.Issue(b.Id("lease.mismatch"), delivery.Item);
            });
        }

        [HarmonyPatch(typeof(VendingMachineHelper), nameof(VendingMachineHelper.UnlockVendingMachine))]
        static class LeasedMachine
        {
            static void Prefix(int __0, out Delivery __state) => __state = __0 == 0 ? Landlord(Machine) : null;
            static void Postfix(Delivery __state) => Lease(__state);
        }

        [HarmonyPatch(typeof(VendingFountainHelper), nameof(VendingFountainHelper.UnlockVendingFountain))]
        static class LeasedFountain
        {
            static void Prefix(out Delivery __state) => __state = Landlord(Fountain);
            static void Postfix(Delivery __state) => Lease(__state);
        }
    }
}
