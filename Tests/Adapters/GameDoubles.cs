// Minimal synthetic state for the observers. All transfers, prices and callback
// sequences come from the tests. No code here loads or emulates a game scene.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace HarmonyLib
{
    class HarmonyPatch : Attribute
    {
        public HarmonyPatch() { }
        public HarmonyPatch(Type type, string method, params Type[] args) { }
    }
    class HarmonyPrepare : Attribute { }
    class HarmonyTargetMethods : Attribute { }
}

namespace UnityEngine
{
    static class Time { public static int frameCount = 1; }
    static class Debug { public static void LogWarning(string message) => throw new Exception(message); }
}

namespace ProbablyAccountant
{
    static class Main
    {
        internal static Book Current;
        internal static void Warn(string message) => throw new Exception(message);
    }

    static class ModHelper
    {
        internal static string Version = "1.0.1.5";
        internal static string GetGameVersion() => Version;
    }

    static class ModReflect
    {
        // Unique MethodBase tokens let Story.Prepare register its real rules.
        // The tokens have no bodies and cannot verify the game's target signatures.
        internal static MethodBase Target(string type, string method, Type[] args) =>
            new DynamicMethod(type + "." + method, typeof(void), args);
    }

    class BarterOffer { internal bool isFreeReward; }
    class StoreClient
    {
        internal bool isBusinessComplete;
        internal BarterOffer barterOffer = new BarterOffer();
        internal string identifier;
        internal StoreClient GetClientBlueprint() => this;
    }

    class PlayerStore
    {
        internal static PlayerStore Instance;
        internal StoreClient currentClientInstance = new StoreClient();
        internal int playerCash;
        internal RunStats runStats = new RunStats();
        internal bool IsPayingRent() => false;
        internal bool IsPropertyPaid => false;
        internal bool isPayingMortgage => false;
        internal int mortgageTotalWeeks => 0;
        internal int propertyBoughtAt => 0;
        internal int mortgageDownPaid => 0;
        internal int mortgageWeekLeft => 0;
        internal int temporaryRent => 0;
        internal int rentValue => 0;
        public void AcceptBarter() { }
        public void GetWholesalePrice() { }
        public void StealItem() { }
        public void ClearTrash() { }
        public void Repo() { }
    }

    class RunStats
    {
        internal int georgioLent => 0;
        internal int georgioPaidBack => 0;
        internal int storePrice => 0;
        internal int itemsSold { get; set; }
        internal int totalSales { get; set; }
        internal int stockSpent => 0;
        internal int drJacksonSpent => 0;
        public void OnItemBought() { }
        public void OnItemSold() { }
        public void OnVendingSale() { }
        public void OnFountainSale() { }
        public void OnRentPaid() { }
        public void OnRentMissed() { }
        public void OnServicePaid() { }
        public void OnWildUpgradeBought() { }
        public void OnPermitBought() { }
        public void OnInspectorBribe() { }
        public void OnStoreBoughtWithCash() { }
        public void OnMortgageTaken() { }
        public void OnMortgagePayment() { }
        public void OnGeorgioLoan() { }
        public void OnGeorgioPayback() { }
    }

    class GameInventory
    {
        internal GameItem parent;
        internal readonly List<GameItem> childItems = new List<GameItem>();
        internal GameItem GetParentItem() => parent;
        internal IEnumerable<GameItem> Contents() =>
            childItems.SelectMany(i => new[] { i }.Concat(i.FindAllChildItems()));

        internal GameItem Add(string id, int qty = 1, int value = 1, int uniqueId = 0)
        {
            var item = new GameItemElement {
                identifier = id, unitCount = qty, unitValue = value, uniqueId = uniqueId
            };
            item.MoveTo(this);
            return item;
        }
    }

    class GameGridInventory : GameInventory { }

    class GameItem
    {
        internal string identifier;
        internal int uniqueId, unitCount, unitValue, charge, count, progress;
        internal int unitBaseValue => 0;
        internal object mayStackItemFunc => null;
        internal GameInventory parentInventory;
        internal readonly GameInventory children;
        internal GameItem() { children = new GameInventory { parent = this }; }
        internal void MoveTo(GameInventory destination)
        {
            parentInventory?.childItems.Remove(this);
            parentInventory = destination;
            destination?.childItems.Add(this);
        }
        internal void Destroy() { MoveTo(null); destroyed = true; }
        protected bool destroyed;
        internal List<GameItem> FindAllChildItems() => children.Contents().ToList();
        internal bool IsTag(string tag) => tag == PowerHelper.POWER_SOURCE_ITEM_TAG && identifier == "battery";
        internal int ReadTagInt(string tag) => tag == PowerHelper.POWER_SOURCE_ITEM_ENERGY ? charge : count;
        internal bool IsGameItemType(string type) => type == TypeHelper.MATERIAL && identifier == "wood";
        internal int GetComplexeItemValue() => 0;
        internal int GetItemMiscValue(bool a, bool b, bool c, bool d, bool e) => 0;
    }

    class GameItemElement : GameItem { public bool IsDestroyed() => destroyed; }
    class EmporiumEntry
    {
        internal static EmporiumEntry Instance;
        internal readonly GameInventory stock = new GameInventory();
        internal readonly GameInventory hidden = new GameInventory();
        internal readonly GameInventory afterHours = new GameInventory();
        internal readonly GameInventory offsite = new GameInventory();
        internal readonly List<GameItem> aliases = new List<GameItem>();
        internal GameItem cassettePlayer;
        internal GameItem trashcan => null;
        internal List<GameItem> GetAllOwnedItems(bool isBurglary, bool includeAfterhour)
        {
            var result = stock.Contents().ToList();
            if (!isBurglary) result.AddRange(hidden.Contents());
            if (includeAfterhour) result.AddRange(afterHours.Contents());
            result.AddRange(aliases);
            return result;
        }
    }

    static class HiddenStashHelper
    {
        internal static IEnumerable<GameItem> GetParkedItems() => EmporiumEntry.Instance.offsite.Contents();
    }

    static class GeneralHelper
    {
        internal const string IMPORTANT_TAG = "important";
        internal static bool IsItemEffectivelyOwned(GameItem item) =>
            item.parentInventory != null && item.identifier != "foreign";
        internal static bool IsItemOwned(GameItem item) => IsItemEffectivelyOwned(item);
    }

    class PowerHelper
    {
        internal const string POWER_SOURCE_ITEM_TAG = "source", POWER_SOURCE_ITEM_ENERGY = "charge";
        internal static int GetPowerSourceItemValue(GameItem item) => item.charge;
        public void DrawPowerSource() { }
        public void TryRemoveEnergy() { }
        public void RemoveMaxEnergy() { }
        public void ChargeBattery() { }
    }
    class CurrentConverterHelper
    {
        internal static bool IsCurrentConverter(GameItem item) => item.identifier == "converter";
        public void Supply() { }
    }
    class RecyclerHelper
    {
        internal const int PROGRESS_PER_OUTPUT = 100, PROGRESS_SCALE = 100;
        internal const string LAST_NIGHT_COUNT_INT = "count";
        internal static readonly Dictionary<string,int> OutputNames =
            new Dictionary<string,int> { { "metal", 0 }, { "glass", 0 } };
        internal static readonly string[] SupplyOutputs = Array.Empty<string>();
        internal static int GetProgress(GameItem machine, string id) => id == "glass" ? machine.progress : 0;
        public void RunNight() { }
    }

    // Remaining members exist only to compile unrelated paths and nameof expressions.
    static class TypeHelper
    {
        internal const string MATERIAL = "raw", BASIC_MATERIAL = "basic", REFINED_MATERIAL = "refined",
            MACHINE = "machine", DOCUMENT = "document";
    }
    static class WaterHelper { internal static int GetContainerPrice(GameItem item) => 0; }
    static class HypertechBatteryHelper { internal static bool IsHypertechBattery(GameItem item) => false; }
    static class StoreService { internal const string POWER_SERVICE = "power"; }
    static class VendingLease
    {
        internal static void NetworkPaid(Book book, int value) => throw new NotSupportedException();
    }
    class MaterialCompactorHelper
    {
        internal const string COMPACTED_TAG = "pack";
        internal string materialId => null;
        internal static MaterialCompactorHelper KindOfCompacted(GameItem item) => null;
        internal static int GetCount(GameItem item) => item.unitCount;
        internal static GameInventory GetGrid(GameItem item) => item.children;
        public void AddLooseTo() { }
        public void TryAbsorb() { }
        public void TakeOneOut() { }
    }
    class MachineProgressHelper
    {
        public void ConsumeRequiredAdditionalItems() { }
        internal static List<GameItem> GetItemsToConsume(GameItem item, List<GameItem> items) => items;
        internal static bool IsRequiredItemCountedInUses(GameItem item, string id) => false;
    }
    class ContrabandHelper
    {
        public void DisposeContraband() { }
        internal static List<GameItem> GetSeizedItems(List<GameItem> items) => items;
    }
    class StartingPerkContent
    {
        public void HandleNightEating() { }
        internal static int GetNightEatingKcal(GameItem item) => 0;
    }
    static class StartingPerk { internal static bool IsNightEating() => false; }
    class MachinePrinter { public void StampPrintMaterials() { } public void CancelPrinting() { } }
    class CraftingRecipe { public void Craft() { } }
    class NegociationUIManager { public void OnWholesaleClick() { } }
    class VendingMachineHelper { public void HandleNight() { } public void TransferCashToPlayer() { } }
    class ScavHelper { public void ScavengeDumpingGrounds() { } }
    class HealthData { public void ConsumeImmunivax() { } public void ConsumeNarcotic() { } }
    class HusbandryHelper { public void CreateButcherCuts() { } public void OnButcher() { } }
    class MachineAutoButcher { }
    class AquacultureHelper { public void CreateFilletPieces() { } public void OnFillet() { } }
    class HydroponicHelper { public void ContinueGrowing() { } }
    class PlantHarvest { }
    class PlantHarvestContext { public GameItem seed { get; set; } }
    class DeconstructorHelper { public void RunNight() { } }
    class RuinedMachineHelper { public void StripNextPart() { } }
    class MachineHelper { public void OnMachineActioned() { } }
}
