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

        // Scope the stats callback to the actual purchase. New-game perks and
        // other callers of Unlock do not pay for a Wild purchase.
        sealed class Purchase
        {
            internal Purchase Parent;
            internal int Before;
            internal int? Paid;
            internal bool Invalid, Matched, Device;
            internal Delivery Delivery;
        }
        static Purchase active;
        static Purchase Begin()
        {
            var scope = Economy.Capture("network.start", () =>
                new Purchase { Parent = active, Before = Economy.Cash });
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
            if (active.Paid.HasValue || value < 0 || active.Before - (decimal)Economy.Cash != value)
                active.Invalid = true;
            active.Paid = value;
        }

        [HarmonyPatch(typeof(NetworkUpgrade), nameof(NetworkUpgrade.Unlock))]
        static class Identify
        {
            static void Prefix(NetworkUpgrade __instance)
            {
                var scope = active;
                if (scope == null || !scope.Paid.HasValue || scope.Matched) return;
                Economy.Observe("network.identify", b =>
                {
                    var id = __instance.id;
                    if (string.IsNullOrEmpty(id) || !PlayerStore.Instance.networkUpgrade.TryGetValue(id, out var upgrade)
                        || !ReferenceEquals(upgrade, __instance)) return;
                    scope.Matched = true;
                    if (id != "VENDING_MACHINE" && id != "VENDING_FOUNTAIN") return;
                    scope.Device = true;
                    scope.Delivery = Snapshot(id == "VENDING_MACHINE" ? Machine : Fountain);
                });
            }
        }

        static void Complete(Purchase scope)
        {
            Leave(scope);
            if (scope == null || !scope.Paid.HasValue) return;
            Economy.Observe("network", b =>
            {
                int cash = scope.Paid.Value;
                if (scope.Invalid || !scope.Matched || (scope.Device && scope.Delivery == null))
                    b.Issue(b.Id("network.mismatch"));
                else if (scope.Device) Receive(b, scope.Delivery, cash, "network.device");
                else if (cash > 0) b.Post(b.Id("network"), A.Expense, A.Cash, cash, Flow.Operating);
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
