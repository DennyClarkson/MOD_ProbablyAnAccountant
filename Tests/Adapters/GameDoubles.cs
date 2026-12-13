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
    partial class StoreClient
    {
        internal bool isBusinessComplete;
        internal BarterOffer barterOffer = new BarterOffer();
        internal string identifier;
        internal StoreClient GetClientBlueprint() => this;
    }

    partial class PlayerStore
    {
        internal static PlayerStore Instance;
        internal enum StoreState { CLOSED, OPEN, MORNING }
        internal StoreState storeState;
        internal List<StoreService> storeService;
        internal StoreClient currentClientInstance = new StoreClient();
        internal bool dumpingGroundStashFound;
        internal sealed class AfterhourData { internal int serpicoFoodKcal; }
        readonly AfterhourData afterhourData = new AfterhourData();
        internal static AfterhourData GetStoreClientData() => Instance.afterhourData;
        internal int playerCash;
        internal int loanOfferedToGeorgio, dayWhenLoanOfferedGeorgio;
        internal RunStats runStats = new RunStats();
        public void AcceptBarter() { }
        public void GetWholesalePrice() { }
        public void StealItem() { }
        public void ClearTrash() { }
        public void Repo() { }
        public void EndNight() { }
    }

    partial class RunStats
    {
        internal int georgioLent { get; set; }
        internal int georgioPaidBack { get; set; }
        internal int storePrice { get; set; }
        internal int itemsSold { get; set; }
        internal int totalSales { get; set; }
        internal int stockSpent { get; set; }
        internal int drJacksonSpent => 0;
        public void OnItemBought() { }
        public void OnItemSold() { }
        public void OnScavengedItems() { }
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

    partial class GameInventory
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

    partial class GameItem
    {
        internal string identifier;
        internal int uniqueId, unitCount, unitValue, charge, count;
        internal readonly TagSystem modifiedState = new TagSystem();
        internal int progress
        {
            get => RecyclerHelper.GetProgress(this, "glass");
            set => modifiedState.dict[RecyclerHelper.PROGRESS_INT_PREFIX + "glass"] = new TagState(value);
        }
        internal int unitBaseValue => 0;
        internal object mayStackItemFunc { get; set; }
        internal bool ownedWhenDetached;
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
        internal readonly Dictionary<string, int> tags = new Dictionary<string, int>();
        internal bool IsTag(string tag) => tags.ContainsKey(tag) ||
            tag == PowerHelper.POWER_SOURCE_ITEM_TAG && identifier == "battery";
        internal int ReadTagInt(string tag) => tags.TryGetValue(tag, out int value) ? value :
            tag == PowerHelper.POWER_SOURCE_ITEM_ENERGY ? charge : count;
        internal bool ReadTagBool(string tag) => tags.TryGetValue(tag, out int value) && value != 0;
        internal string slipTitle="";
        internal string ReadTagString(string tag) => tag == MachineDesequencer.DESEQUENCER_TARGET_ID_TAG
            ? conversionTarget : tag == MachineProgressHelper.MACHINE_STATE_TAG && IsTag(tag)
            ? MachineProgressHelper.STATE_WORKING : tag=="SLIP_TITLE" ? slipTitle : "";
        internal GameSlotInventory batterySlot;
        internal bool IsGameItemType(string type) => type == "ACCESS_CARD" ? IsTag("ACCESS_CARD") : type == TypeHelper.MACHINE ? machine :
            type == TypeHelper.DOCUMENT ? IsTag(TypeHelper.DOCUMENT) :
            type == TypeHelper.FOOD ? identifier == "snack" :
            type == TypeHelper.MATERIAL && (identifier == "wood" || IsTag(TypeHelper.MATERIAL));
        internal int GetComplexeItemValue() => 0;
        internal int GetItemMiscValue(bool a, bool b, bool c, bool d, bool e) => 0;
    }

    class GameItemElement : GameItem { public bool IsDestroyed() => destroyed; }
    partial class EmporiumEntry
    {
        internal static EmporiumEntry Instance;
        internal readonly GameInventory stock = new GameInventory();
        public void ClearFrontInv() { }
        internal readonly GameInventory hidden = new GameInventory();
        internal readonly GameGridInventory afterhourInventory = new GameGridInventory();
        internal GameInventory afterHours => afterhourInventory;
        internal readonly GameInventory carry = new GameInventory();
        public void TransferAfterhourToInv() { }
        internal readonly GameInventory offsite = new GameInventory();
        internal readonly List<GameItem> aliases = new List<GameItem>();
        internal GameItem cassettePlayer;
        internal GameItem trashcan { get; set; }
        internal List<GameItem> GetAllOwnedItems(bool isBurglary, bool includeAfterhour)
        {
            var result = stock.Contents().ToList();
            result.AddRange(frontInvinvElement.Contents());
            if (trashcan != null) result.AddRange(trashcan.FindAllChildItems());
            if (!isBurglary) result.AddRange(hidden.Contents());
            if (includeAfterhour) result.AddRange(afterHours.Contents().Concat(carry.Contents()));
            result.AddRange(vendingMachineElement.Contents());
            result.AddRange(vendingFountainElement.Contents());
            result.AddRange(aliases);
            return result;
        }
    }

    static partial class HiddenStashHelper
    {
        internal static IEnumerable<GameItem> GetParkedItems() => EmporiumEntry.Instance.offsite.Contents();
        internal static int GetRepairs(GameItem stash) => stash.ReadTagInt("repairs");
    }

    static partial class GeneralHelper
    {
        internal const string IMPORTANT_TAG = "important";
        internal static bool IsItemEffectivelyOwned(GameItem item) =>
            IsItemOwned(item) && (item.parentInventory?.parent == null || IsItemEffectivelyOwned(item.parentInventory.parent));
        internal static bool IsItemOwned(GameItem item) =>
            (item.parentInventory != null || item.ownedWhenDetached) && item.identifier != "foreign";
    }

    class PowerHelper
    {
        internal const string POWER_SOURCE_ITEM_TAG = "source", POWER_SOURCE_ITEM_ENERGY = "charge";
        internal static int GetPowerSourceItemValue(GameItem item) => item.charge;
        public void CanDrawPowerSource() { }
        public void DrawPowerSource() { }
        public void TryRemoveEnergy() { }
        public void RemoveMaxEnergy() { }
        public void ChargeBattery() { }
    }
    class CurrentConverterHelper
    {
        internal const string CURRENT_CONVERTER_UPGRADE_COUNT_INT = "converterLevel";
        internal const int MAX_UPGRADES = 5;
        internal static bool IsCurrentConverter(GameItem item) => item.identifier == "converter" || item.identifier == "current_converter";
        internal static bool isNightCycle;
        public void GetHostUsage() { }
        public void GetRate() { }
        public void UpdateServiceCost() { }
        public void Supply() { }
    }
    class TagSystem
    {
        internal readonly Dictionary<string, TagState> dict = new Dictionary<string, TagState>();
    }
    class TagState
    {
        readonly int value;
        internal TagState(int value) { this.value = value; }
        internal int GetInt() => value;
    }
    class RecyclerHelper
    {
        internal const string IDENTIFIER = "recycler", RECYCLER_TAG = "recycler", PROGRESS_INT_PREFIX = "progress/";
        internal const int PROGRESS_PER_OUTPUT = 100, PROGRESS_SCALE = 100;
        internal const string LAST_NIGHT_COUNT_INT = "count";
        internal static readonly Dictionary<string,int> OutputNames =
            new Dictionary<string,int> { { "metal", 0 }, { "glass", 0 } };
        internal static readonly string[] SupplyOutputs = Array.Empty<string>();
        internal static int GetProgress(GameItem machine, string id) =>
            machine.modifiedState.dict.TryGetValue(PROGRESS_INT_PREFIX + id, out var tag) ? tag.GetInt() : 0;
        public void RunNight() { }
    }

    // Remaining members exist only to compile unrelated paths and nameof expressions.
    static class TypeHelper
    {
        internal const string MATERIAL = "raw", BASIC_MATERIAL = "basic", REFINED_MATERIAL = "refined",
            MACHINE = "machine", DOCUMENT = "document", FOOD = "food";
    }
    static class FoodItemHelper { internal const string CALORIE_VALUE_TAG = "calories"; }
    static class SerpicoStoryline { public static void OnLeaveDumpingGround() { } }
    static class HypertechBatteryHelper
    {
        internal const string HYPERTECH_BATTERY_OUTPUT_INT = "batteryOutput", HYPERTECH_BATTERY_UPGRADE_COUNT_INT = "batteryLevel";
        internal const int OUTPUT_UPGRADE_STEP = 10;
        internal static bool IsHypertechBattery(GameItem item) => item.identifier == "energy_credit_hyp";
    }
    class StoreService
    {
        internal const string POWER_SERVICE = "power", CURRENT_CONVERTER_SERVICE = "CURRENT_CONVERTER_SERVICE";
        internal const string DEBRIS_REMOVAL_SERVICE = "DEBRIS_REMOVAL_SERVICE";
        internal bool unlocked, isUsing, isMandatory;
        internal int currentCooldown;
        internal string id;
        internal int cost;
    }
    class MaterialCompactorHelper
    {
        internal const string COMPACTED_TAG = "pack", COMPACTED_COUNT_INT = "packed";
        internal string materialId { get; private set; }
        internal static MaterialCompactorHelper KindOfCompacted(GameItem item) =>
            item?.IsTag(COMPACTED_TAG) != true ? null :
            item.identifier == "wood_pack" ? new MaterialCompactorHelper { materialId = "wood" } :
            item.identifier == "common_electronic_tray" ? new MaterialCompactorHelper { materialId = "common_electronic" } :
            item.identifier == "compacted_junk" ? new MaterialCompactorHelper { materialId = "junk" } :
            item.identifier == "compacted_scrap_metal" ? new MaterialCompactorHelper { materialId = "scrap_metal" } : null;
        internal static int GetCount(GameItem item) => Math.Max(1, item.tags.TryGetValue("packed", out int n) ? n : item.unitCount);
        internal static GameInventory GetGrid(GameItem item) => item.children;
        public void AddLooseTo() { }
        public void TryAbsorb() { }
        public void TakeOneOut() { }
        public void UseUnitOn() { }
    }
    class MachineProgressHelper
    {
        internal const string MACHINE_STATE_TAG = "working", STATE_WORKING = "active";
        public void ConsumeRequiredAdditionalItems() { }
        internal static List<GameItem> GetItemsToConsume(GameItem item, List<GameItem> items) => items;
        internal static bool IsRequiredItemCountedInUses(GameItem item, string id) => item.IsTag("uses/" + id);
    }
    static class UseCountHelper
    {
        internal const string USE_COUNT_ITEM_TAG = "supply", CURRENT_USE_COUNT_INT = "uses", MAX_USE_COUNT_INT = "maxUses",
            USE_COUNT_DESTROY_ON_EMPTY_BOOL = "expendable";
    }
    class ContrabandHelper
    {
        public void DisposeContraband() { }
        internal static List<GameItem> GetSeizedItems(List<GameItem> items) =>
            items.Where(i => !i.IsTag("low-level")).ToList();
    }
    partial class StartingPerkContent
    {
        public void HandleNightEating() { }
        internal static int GetNightEatingKcal(GameItem item) => 0;
    }
    static partial class StartingPerk { internal static bool IsNightEating() => false; }
    class MachinePrinter { public void StampPrintMaterials() { } public void FinishPrinting() { } public void CancelPrinting() { } }
    class CraftingRecipe { public void Craft() { } public void TryCraftInside() { } }
    partial class NegociationUIManager { public void OnWholesaleClick() { } }
    class ScavHelper
    {
        internal const string SCAV_SCANNER_DOUBLE_CHANCE = "scanner";
        internal const int SCAV_SCANNER_MAX_DOUBLE_CHANCE = 100;
        public void ScavengeDumpingGrounds() { }
    }
    partial class HealthData { public void ConsumeImmunivax() { } public void ConsumeNarcotic() { } }
    partial class HusbandryHelper { public void CreateButcherCuts() { } public void OnButcher() { } }
    class MachineAutoButcher { }
    class AquacultureHelper { public void CreateFilletPieces() { } public void OnFillet() { } }
    partial class GameItem
    {
        internal GameSlotInventory seedSlot, waterSlot;
        internal GameGridInventory outputSlot;
    }
    class MachineHydroponic
    {
        internal static GameSlotInventory GetInputSlot(GameItem machine) => machine.seedSlot;
        internal static GameItem GetWaterSlotItem(GameItem machine) => machine.waterSlot?.childItem;
        internal static GameGridInventory GetOutputSlot(GameItem machine) => machine.outputSlot;
        public void HandleWaterConsumption() { }
    }
    class HydroponicHelper
    {
        internal const string GROWING_PROGRESS_INT = "growing", ASSOCIATED_HYDROPONIC_ID = "host";
        internal static bool IsGrowingSeed(GameItem item) => item.IsTag(GROWING_PROGRESS_INT);
        public void ContinueGrowing() { }
        public void StartNextFruitingCycle() { }
        public void RemovePlantFromHydroponic() { }
    }
    class PlantHarvest { }
    class PlantHarvestContext
    {
        public GameItem seed, hydroponic;
        public GameGridInventory output;
    }
    class DeconstructorHelper { public void RunNight() { } }
    class RuinedMachineHelper { public void StripNextPart() { } }
    class MachineHelper
    {
        internal const string STANDARD_MACHINE_TAG = "standard", MODULE_UPGRADE_STAGE_INT = "moduleStage";
        public void TryDrawCyclePower() { }
        public void OnMachineActioned() { }
        internal static GameInventory GetSlot(GameItem item, int index) =>
            index == 1 ? item.outputSlot : index == 2 ? item.waterSlot : null;
        internal static GameSlotInventory GetBatterySlot(GameItem item) => item.batterySlot;
    }
}
