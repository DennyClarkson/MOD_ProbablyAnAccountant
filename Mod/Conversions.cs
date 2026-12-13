using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace ProbablyAccountant
{
    internal static partial class Economy
    {
        // The regular writer and both module operations deliver through
        // EmporiumTryAdd. Bind the actual new objects to this call, even on
        // overflow. Never infer a conversion from a day-end quantity change.
        [ThreadStatic] static Conversion conversion;

        internal sealed class Conversion
        {
            internal const string Write = "card.write", Restore = "module.restore", Strip = "module.strip";
            internal readonly Book Owner = Main.Current;
            internal readonly int Position = Main.Current.Journal.Count, Day = Main.Current.Day, CashBefore = Cash;
            internal readonly string Source;
            internal readonly GameItem Original, Material, Device;
            internal readonly GameInventory Output, Origin, Supply;
            internal readonly Part Body, Feed;
            internal readonly bool Packed;
            internal GameItem Proxy;
            readonly HashSet<GameItem> existing;
            readonly Dictionary<string, decimal> before;
            readonly Dictionary<string, GameItem> delivered = new Dictionary<string, GameItem>();
            readonly string target;
            internal bool Invalid;

            static bool Card(string id) => id == "ser_keycard" || id == "sup_keycard" || id == "med_keycard"
                || id == "eng_keycard" || id == "sci_keycard" || id == "sec_keycard" || id == "cmd_keycard";
            static bool Plain(GameItem item) => item.unitCount == 1 && Charge(item) == 0 &&
                item.FindAllChildItems().Count == 0 && !Stackable(item);
            static bool Access(GameItem item) => item.IsGameItemType("ACCESS_CARD") && !item.IsTag("HACKED_KEYCARD_TAG");
            static bool NewPart(GameItem item) => item != null && item.parentInventory == null &&
                item is GameItemElement e && !e.IsDestroyed() && Plain(item) && !item.IsTag("BOUGHT_PRICE_TAG")
                && !item.IsTag(MaterialCompactorHelper.COMPACTED_TAG);

            Conversion(string source, GameItem original, GameItem material, GameItem device, GameInventory output, string goal)
            {
                Source = source;
                Original = original;
                Material = material;
                Device = device;
                Origin = original.parentInventory;
                Output = output;
                target = goal;
                Body = Describe(original);
                if (material != null)
                {
                    Supply = material.parentInventory;
                    Feed = Describe(material);
                    Packed = material.IsTag(MaterialCompactorHelper.COMPACTED_TAG);
                }
                existing = new HashSet<GameItem>(Stock());
                before = existing.GroupBy(Key).ToDictionary(g => g.Key, g => g.Sum(Quantity));
            }

            internal static Conversion Begin(string source, GameItem original, GameItem material = null,
                GameItem device = null, GameInventory output = null)
            {
                if (conversion != null) { conversion.Invalid = true; return null; }
                if (!Held(original) || original.uniqueId <= 0 || !Plain(original) ||
                    !original.parentInventory.childItems.Contains(original)) return null;
                string goal = null;
                if (source == Write)
                {
                    if (!Held(device) || device.identifier != "desequencer" || output == null ||
                        output.GetParentItem() != device || Host(original) != device || output == original.parentInventory ||
                        !Access(original) || original.identifier != "blank_keycard" && !Card(original.identifier)) return null;
                    goal = device.ReadTagString(MachineDesequencer.DESEQUENCER_TARGET_ID_TAG);
                    if (!Card(goal)) return null;
                }
                else if (source == Restore)
                {
                    if (original.identifier != "system_module_corrupt" || !original.IsTag("MODULE_TAG") ||
                        original.IsTag("MODULE_STUCK_TAG") || !Held(material) || !Plain(material)) return null;
                    if (material.IsTag(MaterialCompactorHelper.COMPACTED_TAG))
                    {
                        if (material.identifier != "common_electronic_tray" ||
                            MaterialCompactorHelper.KindOfCompacted(material)?.materialId != "common_electronic" ||
                            material.ReadTagInt(MaterialCompactorHelper.COMPACTED_COUNT_INT) != Quantity(material)) return null;
                    }
                    else if (material.identifier != "common_electronic") return null;
                    output = original.parentInventory;
                }
                else
                {
                    if (!Held(device) || original.identifier != "system_module_ruined" || !original.IsTag("MODULE_TAG") ||
                        device.identifier != "screwdriver" && device.identifier != "parts_organizer") return null;
                    output = device.parentInventory;
                }
                var s = new Conversion(source, original, material, device, output, goal);
                if (!s.existing.Contains(original) || s.Body.Account != A.Goods ||
                    !s.Body.Key.StartsWith("item/", StringComparison.Ordinal) || s.before[s.Body.Key] != 1 ||
                    s.existing.Count(i => i.uniqueId == original.uniqueId) != 1 ||
                    device != null && !s.existing.Contains(device) ||
                    material != null && (!s.existing.Contains(material) || s.Feed.Account != A.Raw ||
                        !s.Supply.childItems.Contains(material))) return null;
                return conversion = s;
            }

            bool Accepts(GameItem item)
            {
                string id = item.identifier;
                if (Source == Write) return id == target && Access(item);
                if (Source == Restore) return item.IsTag("MODULE_TAG") && (id == "system_module_performance"
                    || id == "system_module_efficiancy" || id == "system_module_quality");
                return Economy.Material(item) && (id == "common_electronic" || id == "printer_plastic" || id == "junk");
            }

            internal void Receive(GraphNodeStorage grid, GameItem item)
            {
                if (grid != Output || !NewPart(item) || existing.Contains(item) || !Accepts(item) ||
                    delivered.ContainsKey(item.identifier)) Invalid = true;
                else delivered.Add(item.identifier, item);
            }

            bool Consumed(HashSet<GameItem> stock)
            {
                if (!Destroyed(Original) || Origin.childItems.Contains(Original) || stock.Contains(Original) ||
                    stock.Any(i => i.uniqueId == Original.uniqueId) || Key(Original) != Body.Key) return false;
                if (Device != null && (!Held(Device) || !stock.Contains(Device))) return false;
                if (Source == Write) return Output.GetParentItem() == Device && Origin.GetParentItem() == Device &&
                    Device.ReadTagString(MachineDesequencer.DESEQUENCER_TARGET_ID_TAG) == target;
                if (Source == Strip) return Device.parentInventory == Output;
                // UseUnitOn passes a detached proxy into RestoreModule, then
                // removes one unit from the real tray after the inner return.
                if (Packed && (Proxy == null || !Destroyed(Proxy)) || Key(Material) != Feed.Key) return false;
                if (Feed.Qty == 1) return Destroyed(Material) && !Supply.childItems.Contains(Material) && !stock.Contains(Material);
                return Packed && Held(Material) && stock.Contains(Material) && Material.parentInventory == Supply &&
                    Material.IsTag(MaterialCompactorHelper.COMPACTED_TAG) &&
                    Material.ReadTagInt(MaterialCompactorHelper.COMPACTED_COUNT_INT) == Feed.Qty - 1;
            }

            bool Reconciled(Book book, HashSet<GameItem> stock, Part part, int delta)
            {
                before.TryGetValue(part.Key, out var prior);
                if (stock.Where(i => Key(i) == part.Key).Sum(Quantity) != prior + delta) return false;
                if (!book.Lots.TryGetValue(part.Key, out var lot)) return prior == 0 || delta < 0;
                return lot.Type == part.Type && lot.Account == part.Account && lot.Qty == prior;
            }

            bool Post(Book book)
            {
                if (Invalid || Cash != CashBefore || delivered.Count != (Source == Strip ? 3 : 1)) return false;
                var stock = new HashSet<GameItem>(Stock());
                if (!Consumed(stock) || !Reconciled(book, stock, Body, -1) ||
                    Feed != null && !Reconciled(book, stock, Feed, -1)) return false;
                var outputs = new List<Part>();
                foreach (var pair in delivered)
                {
                    var item = pair.Value;
                    if (!Held(item) || !stock.Contains(item) || !item.parentInventory.childItems.Contains(item) ||
                        !Plain(item) || pair.Key != item.identifier || !Accepts(item) || item.IsTag("BOUGHT_PRICE_TAG") ||
                        item.IsTag(MaterialCompactorHelper.COMPACTED_TAG)) return false;
                    var part = Describe(item);
                    if (Source == Strip ? part.Account != A.Raw : part.Account != A.Goods || item.uniqueId <= 0 ||
                        !part.Key.StartsWith("item/", StringComparison.Ordinal) ||
                        existing.Any(i => i.uniqueId == item.uniqueId) || stock.Count(i => i.uniqueId == item.uniqueId) != 1)
                        return false;
                    if (!Reconciled(book, stock, part, 1)) return false;
                    outputs.Add(part);
                }
                if (Feed != null) Feed.Qty = 1;
                string job = book.Id(Source + "/batch");
                if (book.Lots.ContainsKey(job)) return false;
                book.Start(book.Id(Source + ".start"), job, Feed == null ? new[] { Body } : new[] { Body, Feed });
                book.Finish(book.Id(Source + ".finish"), job, outputs.ToArray());
                return true;
            }

            internal static void End(Conversion s, bool complete)
            {
                if (s == null || s != conversion) return;
                conversion = null;
                if (!complete) return;
                Observe(s.Source, b =>
                {
                    if (b != s.Owner || b.Day != s.Day || b.Journal.Count != s.Position ||
                        !Destroyed(s.Original) && s.delivered.Count == 0) return;
                    if (!s.Post(b)) b.Issue(b.Id(s.Source + ".review"), s.Body.Key);
                });
            }
        }

        [HarmonyPatch(typeof(MachineDesequencer), nameof(MachineDesequencer.FinishDesequencer))]
        static class WriteCard
        {
            static void Prefix(GameItem __0, GameSlotInventory __1, GameSlotInventory __2, out Conversion __state) =>
                __state = Capture(Conversion.Write, () => __1?.childItems.Count == 1 && __1.childItem?.parentInventory == __1
                    ? Conversion.Begin(Conversion.Write, __1.childItem, device: __0, output: __2) : null);
            static void Postfix(Conversion __state) => Conversion.End(__state, true);
            static void Finalizer(Conversion __state) => Conversion.End(__state, false);
        }

        [HarmonyPatch(typeof(ModuleHelper), nameof(ModuleHelper.RestoreModule))]
        static class RestoreModule
        {
            static void Prefix(GameItem __0, GameItem __1, out Conversion __state) =>
                __state = Capture(Conversion.Restore, () =>
                {
                    if (__0?.identifier != "system_module_corrupt" || __1?.identifier != "common_electronic") return null;
                    var s = conversion;
                    if (s != null && s.Packed && s.Original == __0 && s.Proxy == null && __1.parentInventory == null)
                    {
                        s.Proxy = __1;
                        return null;
                    }
                    return Conversion.Begin(Conversion.Restore, __0, __1);
                });
            static void Postfix(Conversion __state) => Conversion.End(__state, true);
            static void Finalizer(Conversion __state) => Conversion.End(__state, false);
        }

        [HarmonyPatch(typeof(ToolDirectory), nameof(ToolDirectory.DoScrewdriverJob))]
        static class StripModule
        {
            static void Prefix(GameItem __0, GameItem __1, out Conversion __state) =>
                __state = Capture(Conversion.Strip, () => __1?.identifier == "system_module_ruined"
                    ? Conversion.Begin(Conversion.Strip, __1, device: __0) : null);
            static void Postfix(Conversion __state) => Conversion.End(__state, true);
            static void Finalizer(Conversion __state) => Conversion.End(__state, false);
        }

        static void ConversionOffer(GraphNodeStorage target, GameItem item)
        {
            var s = conversion;
            if (s != null) Observe(s.Source, b => s.Receive(target, item));
        }
    }
}
