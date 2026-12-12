using System.Collections.Generic;

namespace ProbablyAccountant
{
    partial class PlayerStore
    {
        internal bool isVendingMachineUnlocked, isVendingFountainUnlocked;
        internal readonly Dictionary<string, NetworkUpgrade> networkUpgrade = new Dictionary<string, NetworkUpgrade>();
        internal bool IsPropertyPaid, isPayingMortgage;
        internal bool IsPayingRent() => !IsPropertyPaid && !isPayingMortgage;
        internal int mortgageTotalWeeks, propertyBoughtAt, mortgageDownPaid, mortgageWeekLeft;
        internal const int LEGACY_DOWN_PAYMENT = 3000, LEGACY_MORTGAGE_WEEK_COUNT = 14;
        internal int temporaryRent, rentValue;
    }

    partial class GameItem
    {
        internal bool machine;
        internal int till { get => tags["VENDING_CASH"]; set => tags["VENDING_CASH"] = value; }
        internal int volume, containerPrice;
    }

    class GraphNodeStorage { }
    partial class GameInventory : GraphNodeStorage { }
    static class GraphUtils
    {
        public static void EmporiumTryAdd(GraphNodeStorage target, GameItem item) { }
    }

    class GameSlotInventory : GameInventory
    {
        internal GameItem childItem => childItems.Count == 0 ? null : childItems[0];
    }

    partial class EmporiumEntry
    {
        internal GameInventory backInvinvElement => stock;
        internal readonly GameSlotInventory vendingMachineElement = new GameSlotInventory();
        internal readonly GameSlotInventory vendingFountainElement = new GameSlotInventory();
    }

    class NetworkUpgrade
    {
        internal string id;
        internal bool unlocked;
        public bool IsUnlocked() => unlocked;
        public void Unlock() { }
    }
    class WildNetworkUI { }
    class WildUIManager { public void OnUnlockClicked() { } }
    class VendingMachineHelper
    {
        public void UnlockVendingMachine() { }
        public void UpgradeCapacity() { }
        public void UpgradeAttractiveness() { }
        public void HandleNight() { }
        public void TransferCashToPlayer() { }
    }
    class VendingFountainHelper
    {
        public void UnlockVendingFountain() { }
        public void SimulateWaterSale() { }
        internal static GameItem GetWaterSource(GameSlotInventory slot) => slot.childItem;
    }
    static partial class WaterHelper
    {
        internal static int GetContainerPrice(GameItem item) => item.containerPrice;
        internal static int GetCurrentCapacityUL(GameItem item) => item.volume;
    }

    // Unrelated ExtraEconomy hooks only need these member names to compile.
    partial class StoreClient
    {
        internal enum ClientIntent { INFORMATION_DEALER }
        internal ClientIntent clientIntent => default;
        internal bool isIntroduced => false;
        internal int serviceCost => 0;
    }
    class StoreRequest
    {
        internal int requiredItemCount => 0;
        internal int creditReward => 0;
        public void FillRequest() { }
    }
    partial class PlayerStore
    {
        internal readonly List<StoreRequest> storeRequests = new List<StoreRequest>();
        public void GrantWantedCaptureReward() { }
    }
    partial class GameItem { public void ActivateSlotItem() { } }
    class AppraisalServiceHelper { public void GiveAppraisalFee() { } }
    class LouOperativeHelper { }
    partial class NegociationUIManager { public void OnOfferAcceptClick() { } }
    class LotteryHelper
    {
        internal const string LOTTERY_IS_WINNING_TAG = "winner";
        public void TryRedeemPrize() { }
    }
    class CommissaryUIManager { public void OnRedeemAllLottery() { } }
    partial class HealthData
    {
        public void ConsumeAlcohol() { }
        public void ConsumeNicotine() { }
        public void RemoveOneRandomAddiction() { }
        public void ConsumeNarcoticRelief() { }
    }
    partial class StartingPerkContent { public void TakeZeroChew() { } }
    static partial class HiddenStashHelper { public static void Repair() { } }
    class AnimalCage { public void Repair() { } public void UpgradeSize() { } }
    class MachineFridge { public void UpgradeStorage() { } public void UpgradePowerEfficiency() { } }
    class MachineBottlePrinter { public void UpgradePrinter() { } }
    class MachineRAS
    {
        public void UpgradeWidth() { }
        public void UpgradeHeight() { }
        public void UpgradePowerEfficiency() { }
    }
    class ReactorHelper { public void Upgrade() { } }
    class WaterTankHelper { public void Upgrade() { } }
    partial class HusbandryHelper { public void UpgradeVacuumRobot() { } }
}
