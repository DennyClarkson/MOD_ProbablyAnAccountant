using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ProbablyAccountant
{
    // These observers use the game's settlement arguments. No game state, tags,
    // callbacks, prices or inventory slots are modified by the accountant.
    internal static partial class Economy
    {
        internal static int Cash => PlayerStore.Instance.playerCash;

        // All postings are synchronous. No frame queue can outlive a save/load.
        sealed class WholesaleReceipt
        {
            internal Book Owner;
            internal int Before, Price = -1;
            internal readonly List<Part> Items = new List<Part>();
            internal readonly HashSet<GameItem> Seen = new HashSet<GameItem>();
        }
        static WholesaleReceipt wholesale;
        [ThreadStatic] static Book nightOwner;
        [ThreadStatic] static Disposal disposal;
        internal static void Reset()
        {
            conversion = null;
            wholesale = null;
            nightOwner = null;
            disposal = null;
            freeTrades = new ConditionalWeakTable<GameItem,FreeTrade>();
            ResetPower();
            ResetGrowing();
            bottleRun = null;
        }

        // One patch per game method. Each observer accepts only its own
        // active operation, exact input/output references and delivery slot.
        [HarmonyPatch(typeof(GraphUtils), nameof(GraphUtils.EmporiumTryAdd),
            new[] { typeof(GraphNodeStorage), typeof(GameItem) })]
        static class StockDelivery
        {
            static void Prefix(GraphNodeStorage __0, GameItem __1)
            {
                VendingLease.KitOffer(__0, __1);
                MoreProduction.FurnaceOffer(__0, __1);
                ConversionOffer(__0, __1);
                OtherProduction.BeginSpill(__0, __1);
            }
            static void Postfix(GraphNodeStorage __0, GameItem __1) => OtherProduction.FinishSpill(__0, __1);
        }

        internal static void Observe(string source, Action<Book> record)
        {
            var b = Main.Current;
            if (b == null) return;
            try { record(b); }
            catch (Exception ex)
            {
                Main.Warn(source + " " + ex.Message);
                try { b.Issue(b.Id(source + ".error")); }
                catch (Exception diagnostic) { Main.Warn(diagnostic.Message); }
            }
        }

        internal static T Capture<T>(string source, Func<T> read)
        {
            T result = default;
            Observe(source, b => result = read());
            return result;
        }

        static bool Material(GameItem item) =>
            item.IsGameItemType(TypeHelper.MATERIAL) || item.IsGameItemType(TypeHelper.BASIC_MATERIAL)
            || item.IsGameItemType(TypeHelper.REFINED_MATERIAL);

        // GetUniqueID() assigns IDs to unnumbered objects, so only read uniqueId.
        // Homogeneous stock and stackable units share a weighted-average pool.
        // BlackLampHelper installs an always-false stacking predicate. Never
        // invoke arbitrary predicates installed by another mod to test a key.
        static bool Stackable(GameItem item) =>
            item.mayStackItemFunc != null && item.identifier != "black_lamp";

        internal static string Key(GameItem item)
        {
            if (item.uniqueId == 0 || Stackable(item) || Material(item)
                || (item.identifier == "black_lamp" && Main.Current?.Lots.ContainsKey("pool/black_lamp") == true))
                return "pool/" + item.identifier;
            return "item/" + item.uniqueId + "/" + item.identifier;
        }

        static decimal Base(GameItem item)
        {
            // Same components as GetBaseValue, without charging for children twice.
            decimal value = item.unitValue + (decimal)item.GetComplexeItemValue()
                + item.GetItemMiscValue(false, false, false, false, false)
                + WaterHelper.GetContainerPrice(item);
            // Ordinary stacks carry a unit value. A compacted bundle's price
            // already covers its entire material count (RemoveUnit reduces it).
            return Math.Max(0m, value) * (item.IsTag(MaterialCompactorHelper.COMPACTED_TAG)
                ? 1 : Math.Max(1, item.unitCount));
        }

        // A normal battery carries two assets. Its nominal energy contribution
        // is the game's own price component after removing the shell base.
        static int Charge(GameItem item) => item != null && item.IsTag(PowerHelper.POWER_SOURCE_ITEM_TAG)
            && !CurrentConverterHelper.IsCurrentConverter(item) && !HypertechBatteryHelper.IsHypertechBattery(item)
            ? Math.Max(0, item.ReadTagInt(PowerHelper.POWER_SOURCE_ITEM_ENERGY)) : 0;

        static decimal? StoredValue(GameItem item)
        {
            if (Charge(item) == 0) return null;
            decimal value = PowerHelper.GetPowerSourceItemValue(item) - (decimal)item.unitBaseValue;
            return value < 0 ? (decimal?)null : value;
        }

        static decimal BodyValue(GameItem item) => Math.Max(0m, Base(item) - StoredValue(item).GetValueOrDefault());
        static Part Energy(GameItem item, decimal qty)
        {
            // A disposable cell with 1–3 units left has a measured BASE of
            // zero. Keep the minimum weight only for dividing a known total.
            decimal? stored = StoredValue(item);
            int units = Math.Max(1, Charge(item));
            return new Part("power/" + Key(item), item.identifier, qty,
                Math.Max(1m, stored.GetValueOrDefault()) / units, A.Energy, stored / units);
        }

        internal static IEnumerable<Part> Components(GameItem item)
        {
            yield return Describe(item);
            int charge = Charge(item);
            if (charge > 0) yield return Energy(item, charge);
        }

        // Count units without revaluing every object sharing a candidate key.
        internal static Dictionary<string, decimal> ComponentCounts(IEnumerable<GameItem> stock, HashSet<string> keys)
        {
            var counts = new Dictionary<string, decimal>();
            void Add(string key, decimal amount)
            {
                counts.TryGetValue(key, out decimal prior);
                counts[key] = prior + amount;
            }
            foreach (var item in stock)
            {
                string key = Key(item);
                if (!keys.Contains(key)) continue;
                Add(key, Quantity(item));
                int charge = Charge(item);
                if (charge > 0) Add("power/" + key, charge);
            }
            return counts;
        }

        internal static decimal Quantity(GameItem item) => Math.Max(1,
            item.IsTag(MaterialCompactorHelper.COMPACTED_TAG) ? MaterialCompactorHelper.GetCount(item) : item.unitCount);

        internal static Part Describe(GameItem item)
        {
            var qty = Quantity(item);
            A account = item.IsGameItemType(TypeHelper.MACHINE) ? A.Equipment :
                Fermentation.InProgress(item) ? A.Wip :
                Material(item) ? A.Raw : A.Goods;
            var part = new Part(Key(item), item.identifier, qty, BodyValue(item) / qty, account);
            if (account == A.Equipment && qty == 1 && part.Key.StartsWith("item/", StringComparison.Ordinal))
                part.RecyclerProgress = OtherProduction.RecyclingProgress(item);
            return part;
        }

        static IEnumerable<GameItem> Bundle(GameItem item)
        {
            yield return item;
            foreach (var child in item.FindAllChildItems())
                if (child != null && child != item && !FixedPanel(child)) yield return child;
        }

        internal static Part[] Parts(IEnumerable<GameItem> roots) =>
            roots.Where(x => x != null).SelectMany(Bundle).Distinct().SelectMany(Components).ToArray();

        // The cost of a dealer's information is the service fee. The slip is
        // only a receipt. Check each vanilla writer's tags to avoid treating
        // unrelated documents (including other mods' vouchers) as receipts.
        static bool InfoSlip(GameItem x) => x.identifier=="slip" && x.IsTag("SLIP_TITLE")
            && x.IsTag("SLIP_BODY") && x.IsTag("SLIP_DATA");

        // Repossession hands over a different form of slip, without
        // SLIP_DATA. Do not exempt user-defined slips with other titles.
        static bool RepoSlip(GameItem x) => x.identifier=="slip" && x.IsTag("SLIP_TITLE")
            && x.IsTag("SLIP_BODY") && !x.IsTag("SLIP_DATA") && x.ReadTagString("SLIP_TITLE")=="Repo Slip";

        static bool Memorandum(GameItem x) => x.IsGameItemType(TypeHelper.DOCUMENT)
            && (x.IsTag(GeneralHelper.IMPORTANT_TAG) || InfoSlip(x) || RepoSlip(x)
                || x.identifier=="sec_slip" && x.IsTag("title") && x.IsTag("body")
                || x.identifier=="procurement_slip" && x.IsTag("PROCUREMENT_HEADER")
                    && x.IsTag("PROCUREMENT_ORDER_BODY") && x.IsTag("PROCUREMENT_DAY"))
            && !x.IsTag("BOUGHT_PRICE_TAG") && Base(x)==0;

        internal static List<GameItem> Stock()
        {
            // Includes both counters, storage, display cases, after-hours, vending
            // and hidden store inventory. The offsite stash has a separate root.
            var owned = EmporiumEntry.Instance.GetAllOwnedItems(isBurglary: false, includeAfterhour: true);
            var player = EmporiumEntry.Instance.cassettePlayer;
            if (player != null) owned.AddRange(player.FindAllChildItems());
            owned.AddRange(HiddenStashHelper.GetParkedItems());
            // Negative IDs -101/-102/-103 are recreated shop fixtures. Filter
            // the fixture itself but keep any stock inside its inventory.
            return owned.Where(x => x != null && x.uniqueId != -101 && x.uniqueId != -102 && x.uniqueId != -103
                && GeneralHelper.IsItemEffectivelyOwned(x) && !Memorandum(x) && !FixedPanel(x)).Distinct().ToList();
        }

        // propertyBoughtAt is the financed amount. A cash purchase records
        // only RunStats.storePrice. Earlier saves omit the down payment and
        // term, for which the game's own LoanPanel uses the legacy constants.
        static int Term(PlayerStore store) => store.mortgageTotalWeeks == 0 && store.propertyBoughtAt > 0
            ? PlayerStore.LEGACY_MORTGAGE_WEEK_COUNT : store.mortgageTotalWeeks;

        static int Down(PlayerStore store) => store.mortgageDownPaid == 0 && store.propertyBoughtAt > 0
            ? PlayerStore.LEGACY_DOWN_PAYMENT : store.mortgageDownPaid;

        static decimal Principal(PlayerStore store, int remaining)
        {
            int term = Term(store);
            if (remaining <= 0 || term < remaining || store.propertyBoughtAt <= 0) return 0;
            return decimal.Round((decimal)store.propertyBoughtAt * remaining / term, 2);
        }

        static int IndividualPrice(GameItem item, Part part)
        {
            // A container price can include children. A split stack can retain
            // the whole purchase price. Neither is a reliable single-item cost.
            if (part.Qty != 1 || Stackable(item) || item.FindAllChildItems().Count != 0
                || !item.IsTag("BOUGHT_PRICE_TAG")) return 0;
            // A price tag survives filling, fermentation and partial use.
            // It can no longer establish the cost of the current contents.
            if (item.IsTag(WineHelper.WINE_CONTAINER_TAG) &&
                (!item.IsTag(WineHelper.WINE_CONTAINER_STATE) || item.ReadTagInt(WineHelper.WINE_CONTAINER_STATE) != 0 ||
                    WaterHelper.GetCurrentCapacityUL(item) > 0)) return 0;
            if (item.IsTag(UseCountHelper.USE_COUNT_ITEM_TAG) && part.Account != A.Equipment &&
                (!item.IsTag(UseCountHelper.CURRENT_USE_COUNT_INT) || !item.IsTag(UseCountHelper.MAX_USE_COUNT_INT) ||
                    item.ReadTagInt(UseCountHelper.MAX_USE_COUNT_INT) <= 0 ||
                    item.ReadTagInt(UseCountHelper.CURRENT_USE_COUNT_INT) != item.ReadTagInt(UseCountHelper.MAX_USE_COUNT_INT)))
                return 0;
            return Math.Max(0, item.ReadTagInt("BOUGHT_PRICE_TAG"));
        }

        internal static void Import(Book b)
        {
            var store = PlayerStore.Instance;
            var stats = store.runStats;
            Commissary.Open(b, false);
            if(store.IsPayingRent()) b.LeaseOpening(store.rentValue,store.temporaryRent);
            if (store.IsPropertyPaid || store.isPayingMortgage)
            {
                decimal price = store.propertyBoughtAt > 0
                    ? (decimal)store.propertyBoughtAt + Down(store) : stats?.storePrice ?? 0;
                if (price > 0) b.Opening(A.Shop, price);
                else b.Issue(b.Id("store.price"));
            }
            if (store.isPayingMortgage)
            {
                decimal remaining = Principal(store, store.mortgageWeekLeft);
                if (remaining > 0) b.Opening(A.Debt, -remaining);
                else b.Issue(b.Id("mortgage.terms"));
            }
            if (stats != null && stats.georgioLent > stats.georgioPaidBack)
                b.OpenGeorgioLoan((decimal)stats.georgioLent - stats.georgioPaidBack);
            else if ((stats == null || stats.georgioLent == 0 && stats.georgioPaidBack == 0) &&
                store.loanOfferedToGeorgio > 0 && store.dayWhenLoanOfferedGeorgio > 0 &&
                store.dayWhenLoanOfferedGeorgio <= b.Day)
                b.OpenGeorgioLoan(store.loanOfferedToGeorgio);
            foreach (var item in Stock())
            {
                var part = Describe(item);
                int price = IndividualPrice(item, part);
                bool actual = price > 0;
                decimal value = actual ? price : Base(item);
                int charge = Charge(item);
                if (charge > 0)
                {
                    var power = Energy(item, charge);
                    decimal? stored = StoredValue(item);
                    if (actual)
                    {
                        decimal energy = Math.Max(1m, stored.GetValueOrDefault());
                        decimal share = decimal.Round(value * energy / (energy + Math.Max(1m, BodyValue(item))), 2);
                        b.Import(power, share);
                        b.Import(part, value - share);
                    }
                    else
                    {
                        // With no transaction total, use only the components
                        // that the game's own BASE actually contains.
                        if (stored > value) stored = null;
                        decimal body = value - stored.GetValueOrDefault();
                        b.Import(power, stored);
                        b.Import(part, body > 0 ? body : (decimal?)null);
                    }
                }
                else b.Import(part, value > 0 ? value : (decimal?)null, !actual);
                if (item.IsTag("VENDING_CASH") && item.ReadTagInt("VENDING_CASH") > 0)
                    b.Opening(A.Receivable, item.ReadTagInt("VENDING_CASH"));
            }
        }

        // v0.1 surveyed the burglary set plus offsite storage. v0.2 also
        // sees hidden storage and the player. Never use a general overage as
        // evidence of capital, or reach across a disabled interval.
        internal static void Resume(Book b)
        {
            Commissary.Open(b, true);
            var yesterday = b.LastClose(b.Day - 1)?.Seal;
            if (yesterday?.Day != b.Day - 1 || b.Journal.Any(e => e.Day == b.Day && e.Kind == Kind.Gap)) return;
            var store = PlayerStore.Instance;
            if (store.isPayingMortgage && store.propertyBoughtAt > 0 &&
                (store.mortgageTotalWeeks == 0 || store.mortgageDownPaid == 0))
                b.ReviewMortgage(store.propertyBoughtAt, Down(store), Principal(store, store.mortgageWeekLeft),
                    store.mortgageDownPaid == 0, store.mortgageTotalWeeks == 0);
            var shop = EmporiumEntry.Instance;
            if (yesterday.Model == 1)
            {
                var old = new HashSet<GameItem>(shop.GetAllOwnedItems(isBurglary: true, includeAfterhour: true));
                old.UnionWith(HiddenStashHelper.GetParkedItems());
                foreach (var group in Stock().Where(i => i.uniqueId > 0).GroupBy(i => i.uniqueId))
                {
                    if (group.Count() != 1) continue;
                    var item = group.First();
                    if (old.Contains(item) || Charge(item) > 0 || item.FindAllChildItems().Count > 0
                        || item.IsTag("VENDING_CASH")) continue;
                    var part = Describe(item);
                    int price = IndividualPrice(item, part);
                    b.AdmitStock(part, price > 0 ? price : BodyValue(item), price == 0);
                }
                return;
            }
            if (yesterday.Model != 2 || !yesterday.Missing || shop.cassettePlayer == null
                || b.LastClose(b.Day - 2)?.Seal.Model != 1 || !b.IsClosed(b.Day - 2)) return;
            // The standard kit is created consecutively inside the player.
            // Bought or relocated tapes, mixed sets and modded contents are
            // deliberately left for review.
            string[] kit = { "cassette3d", "cassette4d", "cassette5d", "cassette6d" };
            var tapes = shop.cassettePlayer.FindAllChildItems().Where(i => i != null).OrderBy(i => i.uniqueId).ToArray();
            if (tapes.Length != kit.Length || tapes[0].uniqueId <= 0) return;
            for (int i = 0; i < kit.Length; i++)
            {
                var tape = tapes[i];
                if (tape.identifier != kit[i] || tape.uniqueId != tapes[0].uniqueId + i
                    || !GeneralHelper.IsItemEffectivelyOwned(tape) || tape.IsTag("BOUGHT_PRICE_TAG")
                    || Charge(tape) > 0 || Stackable(tape)) return;
            }
            b.CorrectOpeningSet(tapes.Select(Describe).ToArray(), yesterday.Day);
        }

        internal static void Audit(Book b)
        {
            var store = PlayerStore.Instance;
            Commissary.Audit(b);
            var debt = store.isPayingMortgage ? Principal(store, store.mortgageWeekLeft) : 0;
            if (debt != -b.Balance(A.Debt)) b.Issue(b.Id("mortgage.balance"));
            var groups = Stock().GroupBy(Key).ToDictionary(g => g.Key, g => g.ToList());
            ReviewGrowing(b, groups.Values.SelectMany(items => items));
            var counts = new Dictionary<string,decimal>();
            b.Nrv.Clear();
            foreach (var pair in groups)
            {
                var key = pair.Key;
                var part = Describe(pair.Value[0]);
                if (pair.Value.Count == 1) Fermentation.Review(b, pair.Value[0], part);
                decimal qty = pair.Value.Sum(Quantity);
                counts[key] = qty;
                decimal charge = pair.Value.Sum(i => (decimal)Charge(i));
                if (charge > 0)
                {
                    var energy = Energy(pair.Value[0], charge);
                    counts[energy.Key] = charge;
                    decimal carried = b.Lots.TryGetValue(energy.Key, out var stored) ? stored.Qty : 0;
                    if (charge == carried && stored.Missing && stored.Cost == 0 && pair.Value.Count == 1 &&
                        pair.Value[0].uniqueId > 0 && StoredValue(pair.Value[0]) is decimal remaining)
                        b.PriceRemaining(energy, remaining);
                    if (charge > carried)
                    {
                        energy.Qty = charge - carried;
                        // A count is not evidence of a second power purchase.
                        // Value the extra charge separately from the shell. A
                        // measured zero and an unreadable price are distinct.
                        decimal? value = 0;
                        foreach (var cell in pair.Value)
                            if (Charge(cell) > 0) value += StoredValue(cell);
                        if (value.HasValue)
                            b.BaseReceipt(b.Id("energy.base"), energy, decimal.Round(value.Value * energy.Qty / charge, 2, MidpointRounding.AwayFromZero));
                        else b.Adjust(b.Id("energy.in"), energy, null);
                    }
                }
                decimal known = b.Lots.TryGetValue(key, out var lot) ? lot.Qty : 0;
                if (qty > known)
                {
                    decimal estimate = pair.Value.Sum(BodyValue) * (qty - known) / qty;
                    part.Qty = qty - known;
                    b.BaseReceipt(b.Id("inventory.in"), part, estimate > 0 ? decimal.Round(estimate,2) : (decimal?)null);
                }
                // Use component base value without temporary events or buyer
                // features. No separate selling cost in the observed checkout.
                if (part.Account != A.Equipment) b.Nrv[key] = pair.Value.Sum(BodyValue);
            }
            foreach (var pair in b.Lots.ToArray())
            {
                if (pair.Key == Book.CommissaryKey) continue;
                var lot = pair.Value;
                if (lot.Account == A.Wip && pair.Key.StartsWith(Book.RecyclingPrefix, StringComparison.Ordinal))
                {
                    OtherProduction.ReviewRecycling(b, pair.Key, lot.Qty, groups);
                    continue;
                }
                if (lot.Qty <= 0 || (lot.Account == A.Wip && !pair.Key.StartsWith("item/", StringComparison.Ordinal)))
                    continue;
                counts.TryGetValue(pair.Key, out decimal count);
                if (lot.Qty > count)
                {
                    var missing = new Part(pair.Key, lot.Type, lot.Qty - count, 1, lot.Account);
                    // One voucher carries quantity, basis and the discrepancy.
                    // Do not add a second empty warning for the same removal.
                    b.Use(b.Id(lot.Missing ? "inventory.partial" : "inventory.out"), missing, A.Suspense);
                }
            }
        }

        // The machine is the durable identity. Neither a delegate generated by
        // the compiler nor a transient chip reference survives save/load.
        static string PrintJob(string key) => "print/" + key;
        internal static GameItem Host(GameItem item) => item?.parentInventory?.GetParentItem();

        static string PowerDestination(Book b, GameItem item)
        {
            var machine = Host(item);
            if (machine == null) return null;
            var job = OtherProduction.PowerJob(b, machine) ?? PrinterPower(b, machine, item);
            return job != null && b.Lots.TryGetValue(job, out var lot) && lot.Account == A.Wip ? job : null;
        }

        [HarmonyPatch(typeof(CurrentConverterHelper), nameof(CurrentConverterHelper.Supply))]
        static class Converter
        {
            static void Prefix(out (Book Owner, int Position, int Cash) __state) =>
                __state = Capture("converter.start", () => (Main.Current, Main.Current.Journal.Count, Cash));
            static void Postfix(GameItem __0, bool __result, (Book Owner, int Position, int Cash) __state) => Observe("converter", b =>
            {
                // Supply can succeed using only store power or during a night
                // simulation without billing. Count only its local deduction.
                if (!__result || CurrentConverterHelper.isNightCycle || __state.Owner != b ||
                    __state.Position != b.Journal.Count) return;
                BottleSupply(__0, __state.Cash);
                if (__state.Cash <= Cash) return;
                var job = PowerDestination(b, __0);
                b.Power(b.Id("converter"), job, (decimal)__state.Cash - Cash);
            });
        }

        // Meter the storage tag before and after an actual draw/charge. The
        // caller's requested amount can be capped, denied or supplied for free.
        sealed class PowerReading
        {
            internal readonly Book Owner = Main.Current;
            internal readonly int Position = Main.Current.Journal.Count;
            internal readonly int Day = Main.Current.Day;
            internal GameItem Source;
            internal GameInventory Slot;
            internal string Key;
            internal int Charge;
            internal bool Applied;
            internal BottleRun Bottle;
            internal WaterRun Water;
        }

        static PowerReading BeforePower(GameItem item) => Capture("power.read", () =>
        {
            if (item == null) return null;
            var meter = new PowerReading { Source = item, Slot = item.parentInventory };
            if (Held(item) && Main.Current.Lots.ContainsKey(Key(item)))
            {
                meter.Key = Key(item);
                meter.Charge = Charge(item);
            }
            return meter;
        });

        static void AfterPower(GameItem item, PowerReading before)
        {
            if (before == null || before.Applied || before.Owner != Main.Current || before.Day != before.Owner.Day ||
                before.Source != item) return;
            before.Applied = true;
            if (before.Key == null) return;
            Observe("power.meter", b =>
            {
                int delta = Charge(item) - before.Charge;
                if (delta == 0) return;
                if (before.Position != b.Journal.Count || before.Slot != item.parentInventory ||
                    !Held(item) || before.Key != Key(item) ||
                    !b.Lots.ContainsKey(before.Key))
                {
                    b.Issue(b.Id("power.unmatched"), before.Key);
                    return;
                }
                var part = Energy(item, Math.Abs(delta));
                if (delta > 0)
                {
                    // No cash is paid by ChargeBattery itself. Separate service
                    // invoices are recognised only by their settlement event.
                    b.Gift(b.Id("power.charge"), part);
                    return;
                }
                if (Recipe.TrackPower(b,item,part)) return;
                var job = PowerDestination(b, item);
                if (job != null)
                    b.Start(b.Id("power.production"), job, part);
                else b.Use(b.Id("power.draw"), part, A.Expense);
            });
        }

        [HarmonyPatch(typeof(PowerHelper), nameof(PowerHelper.DrawPowerSource))]
        static class BatteryDraw
        {
            static void Prefix(GameItem __0, out PowerReading __state)
            {
                __state = BeforePower(__0);
                BeforeBottleDraw(__state);
                BeforeWaterDraw(__state);
            }
            static void Postfix(GameItem __0, int __1, bool __result, PowerReading __state)
            {
                if (__state == null || __state.Applied) return;
                int beforeMeter = __state.Owner.Journal.Count;
                AfterPower(__0, __state);
                if (!__state.Applied || __state.Slot != __0.parentInventory) return;
                if (!__result)
                {
                    // Both water machines ignore a failed draw. A physical
                    // change that still completes needs review, not free power.
                    WaterPowered(__state, beforeMeter, null, false);
                    return;
                }
                var night = paidPower != null && __state.Owner.Journal.Count == __state.Position ? NightDraw(__0, __1) : null;
                FinishBottle(__state, __1, beforeMeter);
                WaterPowered(__state, beforeMeter, night);
                GrowingPower(__0, __state.Position, beforeMeter, night);
                MoreProduction.FurnacePowered(__0, __state.Position, beforeMeter, night);
            }
            static void Finalizer(PowerReading __state)
            {
                if (__state?.Bottle == bottleRun) bottleRun = null;
            }
        }

        [HarmonyPatch(typeof(PowerHelper), nameof(PowerHelper.TryRemoveEnergy))]
        static class GridDraw
        {
            static void Prefix(GameItem __0, out PowerReading __state) => __state = BeforePower(__0);
            static void Postfix(GameItem __0, PowerReading __state) => AfterPower(__0, __state);
        }

        [HarmonyPatch(typeof(PowerHelper), nameof(PowerHelper.RemoveMaxEnergy))]
        static class GridDrain
        {
            static void Prefix(GameItem __0, out PowerReading __state) => __state = BeforePower(__0);
            static void Postfix(GameItem __0, PowerReading __state) => AfterPower(__0, __state);
        }

        [HarmonyPatch(typeof(PowerHelper), nameof(PowerHelper.ChargeBattery), new[] { typeof(GameItem) })]
        static class Recharge
        {
            static void Prefix(GameItem __0, out PowerReading __state) => __state = BeforePower(__0);
            static void Postfix(GameItem __0, PowerReading __state) => AfterPower(__0, __state);
        }

        [HarmonyPatch(typeof(PowerHelper), nameof(PowerHelper.ChargeBattery),
            new[] { typeof(GameItem), typeof(int), typeof(bool) })]
        static class Charger
        {
            static void Prefix(GameItem __0, out PowerReading __state) => __state = BeforePower(__0);
            static void Postfix(GameItem __0, PowerReading __state) => AfterPower(__0, __state);
        }

        // The wholesale checkout rounds the discounted grand total separately
        // from per-item prices. Use the actual price returned to that checkout
        // and only the items confirmed through OnItemBought within its scope.
        [HarmonyPatch(typeof(NegociationUIManager), nameof(NegociationUIManager.OnWholesaleClick))]
        static class Wholesale
        {
            static void Prefix()
            {
                wholesale = null;
                wholesale = Capture("wholesale.start", () =>
                    new WholesaleReceipt { Owner = Main.Current, Before = Cash });
            }
            static void Postfix() => Observe("wholesale", b =>
            {
                var bill = wholesale;
                if (bill?.Owner != b || bill.Items.Count == 0) return;
                bill.Owner = null;
                long paid = (long)bill.Before - Cash;
                if (paid < 0 || paid > int.MaxValue || (paid == 0 && bill.Price != 0))
                {
                    b.Issue(b.Id("wholesale.price"));
                    return;
                }
                // The per-item quotes may round differently from the checkout
                // total. A conflicting quote stays visible for reconciliation.
                if (bill.Price != paid) b.Issue(b.Id("wholesale.price"));
                b.Buy(TradeId(b,"wholesale",(int)paid), paid, bill.Items.ToArray());
            });
            static void Finalizer() => wholesale = null;
        }

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.GetWholesalePrice))]
        static class WholesaleQuote
        {
            static void Postfix(int __result)
            {
                if (wholesale != null && wholesale.Price < 0) wholesale.Price = __result;
            }
        }

        // Use the settled counters for positive trades. Replaying the same
        // observation is harmless. Equal-price successive sales remain distinct.
        static string TradeId(Book b,string source,int amount,bool sell=false)
        {
            var stats=PlayerStore.Instance.runStats;
            if(stats==null || amount<=0) return b.Id(source);
            return source+"/"+b.Day+"/"+(sell?stats.itemsSold+"/"+stats.totalSales:
                stats.stockSpent+"/"+stats.drJacksonSpent);
        }

        // Both RunStats counters skip zero-price transactions. Numbered units
        // survive a reload. Pool keys, in contrast, identify many physical
        // objects, so only deduplicate the same observed object in this book.
        sealed class FreeTrade
        {
            internal Book Owner;
            internal int Day, Next;
            internal Kind Direction;
            internal string Key;
        }
        static ConditionalWeakTable<GameItem,FreeTrade> freeTrades = new ConditionalWeakTable<GameItem,FreeTrade>();

        static bool RepeatFreeTrade(Book b,GameItem item,Kind kind)
        {
            if(item==null) return true;
            string key=Key(item);
            if(item.uniqueId>0 && key.StartsWith("item/",StringComparison.Ordinal))
            {
                // Acquiring the unit again reopens the sale, even on the same day.
                if(b.Lots.ContainsKey(key)==(kind==Kind.Sell)) return false;
                return b.Entries(b.Day,b.Day).Any(e=>e.Kind==kind && Book.Mentions(e,key) &&
                    !e.Lines.Any(l=>l.Debit==A.Cash || l.Credit==A.Cash));
            }
            if(!freeTrades.TryGetValue(item,out var previous) || previous.Owner!=b ||
                previous.Day!=b.Day || previous.Direction!=kind || previous.Key!=key) return false;
            for(int i=previous.Next;i<b.Journal.Count;i++)
                if(b.Journal[i].Kind!=kind && Book.Mentions(b.Journal[i],key)) return false;
            return true;
        }

        static void RememberTrade(Book b,GameItem item,int paid,Kind kind)
        {
            if(item==null) return;
            freeTrades.Remove(item);
            if(paid!=0) return;
            string key=Key(item);
            if(item.uniqueId>0 && key.StartsWith("item/",StringComparison.Ordinal)) return;
            freeTrades.Add(item,new FreeTrade { Owner=b,Day=b.Day,Next=b.Journal.Count,Direction=kind,Key=key });
        }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnItemBought))]
        static class Purchase
        {
            static void Postfix(GameItem __0, int __1) => Observe("buy", b =>
            {
                if (wholesale != null)
                {
                    if (wholesale.Owner != b) return;
                    // Freeze quantities before MoveDealItemToInventory merges
                    // stacks. An individual child can be reported twice.
                    foreach (var item in Bundle(__0))
                        if (wholesale.Seen.Add(item)) wholesale.Items.AddRange(Components(item));
                }
                else
                {
                    if(__1==0 && RepeatFreeTrade(b,__0,Kind.Buy)) return;
                    b.Buy(TradeId(b,"RunStats.OnItemBought",__1), __1, Parts(new[] { __0 }));
                    RememberTrade(b,__0,__1,Kind.Buy);
                }
            });
        }

        // OnItemsSold is called only by BarterOffer.OnBarterAccepted in this
        // build. Determine both sides from the ownership change, not the quote.
        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.AcceptBarter))]
        static class Barter
        {
            [ThreadStatic] static Exchange current;
            sealed class Exchange
            {
                internal Book Owner;
                internal StoreClient Client;
                internal bool Free;
                internal int Before, Position;
                internal Dictionary<GameItem, Part[]> Items;
                internal readonly List<Merge> Merges = new List<Merge>();
            }

            internal static List<Merge> For(GameItem source) =>
                source != null && current != null && current.Owner == Main.Current
                && !current.Items.ContainsKey(source) ? current.Merges : null;

            static void Prefix(out Exchange __state) => __state = current = Capture("barter.start", () =>
            {
                var client = PlayerStore.Instance.currentClientInstance?.GetClientBlueprint();
                if (client == null || client.isBusinessComplete) return null;
                return new Exchange {
                    Owner = Main.Current, Client = client, Free = client.barterOffer?.isFreeReward == true,
                    Before = Cash, Position = Main.Current.Journal.Count,
                    Items = Stock().ToDictionary(i => i, i => Components(i).ToArray())
                };
            });
            static void Finalizer(Exchange __state)
            {
                if (current == __state) current = null;
            }
            static void Postfix(Exchange __state) => Observe("barter", b =>
            {
                if (__state == null || __state.Owner != b || current != __state) return;
                current = null;
                if (!__state.Client.isBusinessComplete) return;
                var after = new HashSet<GameItem>(Stock());
                var merges = __state.Merges;
                if (__state.Position != b.Journal.Count || !Merge.Valid(merges)
                    || merges.Any(m => !after.Contains(m.Target)))
                {
                    b.Issue(b.Id("barter.partial"));
                    return;
                }
                var given = __state.Items.Where(p => !after.Contains(p.Key)).SelectMany(p => p.Value).ToList();
                // Use incoming BASE for merged units. A different price on
                // the existing stack must not reweight a multi-item exchange.
                var received = merges.Select(m => m.Part).ToList();
                foreach (var item in after)
                {
                    bool existed = __state.Items.TryGetValue(item, out var previous);
                    if (existed && !Stackable(item)) continue;
                    decimal merged = merges.Where(m => m.Target == item).Sum(m => m.Part.Qty);
                    if (!existed && merged == 0)
                    {
                        received.AddRange(Components(item));
                        continue;
                    }
                    decimal delta = Quantity(item) - merged - (existed ? previous[0].Qty : 0);
                    if (delta == 0) continue;
                    if (!Stackable(item) || Charge(item) != 0 || item.IsTag(MaterialCompactorHelper.COMPACTED_TAG)
                        || existed && (previous.Length != 1 || previous[0].Key != Key(item))
                        || !existed && delta < 0)
                    {
                        b.Issue(b.Id("barter.partial"));
                        return;
                    }
                    var part = Describe(item);
                    part.Qty = Math.Abs(delta);
                    (delta > 0 ? received : given).Add(part);
                }
                // Eleanor, Lou and Serpico use the barter screen to let the player
                // choose a free reward. Browsing an offer never transfers ownership.
                if (__state.Free && given.Count == 0 && received.Count > 0 && Cash == __state.Before)
                {
                    foreach (var part in received) b.Gift(b.Id("barter.reward"), part);
                    return;
                }
                if (__state.Free || given.Count == 0 || received.Count == 0 || Cash != __state.Before)
                {
                    b.Issue(b.Id("barter.partial"));
                    return;
                }
                // Carrying-value exchange, no cash legs. The temporary clearing
                // lot is opened and fully consumed in this same callback.
                string job = b.Id("exchange");
                b.Start(b.Id("barter.out"), job, given.ToArray());
                b.Finish(b.Id("barter.in"), job, received.ToArray());
            });
        }

        [HarmonyPatch(typeof(VendingMachineHelper), nameof(VendingMachineHelper.HandleNight))]
        static class VendingStock
        {
            static void Prefix(GameInventory __1, out Dictionary<GameItem,Part[]> __state) =>
                __state = Capture("vending.start", () => __1.childItems.ToDictionary(i => i, i => Parts(new[] { i })));
            static void Postfix(GameInventory __1, Dictionary<GameItem,Part[]> __state) => Observe("vending.stock", b =>
            {
                if (__state == null) return;
                foreach (var item in __state.Keys.Except(__1.childItems))
                    foreach (var part in __state[item]) b.Use(b.Id("vending.cost"), part, A.Cost);
            });
        }

        static void Vend(string source, int value) => Observe(source, b =>
        {
            if (value > 0) b.Post(b.Id(source), A.Receivable, A.Sales, value);
        });

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnVendingSale))]
        static class Vending { static void Postfix(int __0) => Vend("vending.sale", __0); }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnFountainSale))]
        static class Fountain { static void Postfix(int __0) => Vend("fountain.sale", __0); }

        [HarmonyPatch(typeof(VendingMachineHelper), nameof(VendingMachineHelper.TransferCashToPlayer))]
        static class VendingCollection
        {
            static void Prefix(GameItem __0, out int __state) =>
                __state = Capture("vending.cash", () => __0.ReadTagInt("VENDING_CASH"));
            static void Postfix(GameItem __0, int __state) => Observe("vending.collect", b =>
            {
                if (__state > 0 && __0.ReadTagInt("VENDING_CASH") == 0)
                    b.Post(b.Id("vending.collect"), A.Cash, A.Receivable, __state, Flow.Operating);
            });
        }

        // These callbacks request destruction. The original may be skipped, the
        // object may already be gone, or a child may be returned to another slot.
        // Confirm the physical loss and reconcile its entire pool before posting.
        sealed class Disposal
        {
            internal readonly Book Owner = Main.Current;
            readonly Disposal outer = disposal;
            readonly int day = Main.Current.Day, startCash = Cash;
            readonly decimal postedCash = Main.Current.Cash;
            readonly Dictionary<GameItem, Part[]> items;
            readonly Dictionary<string, decimal> before, booked;
            readonly HashSet<string> pending;
            bool settled;

            decimal OnBook(string key) => Owner.Lots.TryGetValue(key, out var lot) ? lot.Qty : 0;

            Disposal(List<GameItem> owned, Dictionary<GameItem, Part[]> selected)
            {
                items = selected;
                before = ComponentCounts(owned, new HashSet<string>(items.Keys.Select(Key)));
                booked = before.Keys.ToDictionary(k => k, OnBook);
                if (outer == null || outer.Owner != Owner || outer.day != day) return;
                var stock = new HashSet<GameItem>(owned);
                pending = new HashSet<string>(before.Keys.Where(k => booked[k] > before[k] &&
                    outer.Explains(k, booked[k], before[k], stock)));
            }

            // Expel can call another observer after a removal and before the
            // outer postfix. Only those confirmed objects can explain a deficit.
            bool Explains(string key, decimal prior, decimal observed, HashSet<GameItem> stock)
            {
                if (!before.TryGetValue(key, out decimal start) || booked[key] != prior ||
                    (start != prior && pending?.Contains(key) != true)) return false;
                return start - observed == items.Where(p => Removed(p.Key, stock))
                    .SelectMany(p => p.Value).Where(p => p.Key == key).Sum(p => p.Qty);
            }

            internal static Disposal Read(IEnumerable<GameItem> candidates, List<GameItem> stock = null)
            {
                if (candidates == null) return null;
                var held = candidates.Distinct().Where(Held).ToList();
                if (held.Count == 0) return null;
                var owned = stock ?? Stock();
                var selected = held.Intersect(owned).ToDictionary(i => i, i => Components(i).ToArray());
                if (selected.Count == 0) return null;
                return disposal = new Disposal(owned, selected);
            }

            // A child may still be attached to the destroyed container. Follow
            // only captured objects, never a new host outside the operation.
            bool Removed(GameItem item, HashSet<GameItem> remaining)
            {
                for (int depth = 0; item != null && depth < items.Count; depth++, item = Host(item))
                {
                    if (remaining.Contains(item) || !items.ContainsKey(item)) break;
                    if (Destroyed(item)) return true;
                }
                return false;
            }

            // Settle only the unclaimed part of an enclosing operation. Two
            // distinct stacks may share a key, as may a parent and its child.
            void Claim(string key, decimal quantity, IEnumerable<GameItem> members)
            {
                for (var p = outer; p != null && p.Owner == Owner && p.day == day; p = p.outer)
                {
                    if (!p.before.ContainsKey(key)) continue;
                    p.before[key] -= quantity;
                    p.booked[key] -= quantity;
                    foreach (var item in members)
                        if (p.items.TryGetValue(item, out var parts))
                            foreach (var part in parts.Where(x => x.Key == key)) part.Qty = 0;
                }
            }

            // Harmony also runs the finalizer when the original throws.
            internal void End()
            {
                settled = true;
                while (disposal?.settled == true) disposal = disposal.outer;
            }

            internal void Settle(string source)
            {
                if (settled || disposal != this) return;
                End();
                Observe(source, b =>
                {
                    if (b != Owner || day != b.Day) return;
                    var owned = new HashSet<GameItem>(Stock());
                    var gone = items.Where(p => Removed(p.Key, owned))
                        .SelectMany(p => p.Value.Where(part => part.Qty > 0).Select(part => (Item: p.Key, Part: part))).ToArray();
                    if (gone.Length == 0) return;
                    if (startCash != Cash || postedCash != b.Cash)
                    {
                        b.Issue(b.Id(source + ".mismatch"));
                        return;
                    }
                    var after = ComponentCounts(owned, new HashSet<string>(before.Keys));
                    foreach (var group in gone.GroupBy(p => p.Part.Key))
                    {
                        after.TryGetValue(group.Key, out decimal left);
                        decimal decline = before[group.Key] - left;
                        if (decline <= 0) continue;
                        decimal prior = booked[group.Key];
                        decimal current = OnBook(group.Key);
                        if (prior - current == decline) continue;
                        if (decline > group.Sum(p => p.Part.Qty) || current != prior ||
                            (prior != before[group.Key] && pending?.Contains(group.Key) != true))
                        {
                            b.Issue(b.Id(source + ".mismatch"), group.Key);
                            continue;
                        }
                        var part = group.First().Part;
                        part.Qty = decline;
                        b.Use(b.Id(source), part, A.Loss);
                        Claim(group.Key, decline, group.Select(p => p.Item));
                    }
                });
            }
        }

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.StealItem))]
        static class Theft
        {
            static void Prefix(GameItem __0, out Disposal __state) =>
                __state = Capture("theft.start", () => Held(__0) ? Disposal.Read(Bundle(__0)) : null);
            static void Postfix(Disposal __state) => __state?.Settle("theft");
            static void Finalizer(Disposal __state) => __state?.End();
        }

        [HarmonyPatch(typeof(ContrabandHelper), nameof(ContrabandHelper.DisposeContraband))]
        static class Seizure
        {
            static void Prefix(List<GameItem> __0, out Disposal __state) =>
                __state = Capture("seizure.start", () => __0 == null ? null :
                    Disposal.Read(ContrabandHelper.GetSeizedItems(__0).Distinct().Where(Held).SelectMany(Bundle)));
            static void Postfix(Disposal __state) => __state?.Settle("seizure");
            static void Finalizer(Disposal __state) => __state?.End();
        }

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.ClearTrash))]
        static class Trash
        {
            static void Prefix(out Disposal __state) => __state = Capture("trash.start", () =>
                Disposal.Read(EmporiumEntry.Instance.trashcan?.FindAllChildItems()));
            static void Postfix(Disposal __state) => __state?.Settle("trash");
            static void Finalizer(Disposal __state) => __state?.End();
        }

        // ClearFrontInv also runs when leaving the store. Only actual destruction
        // during EndNight disposes of stock. The back counter is unaffected.
        [HarmonyPatch(typeof(EmporiumEntry), nameof(EmporiumEntry.ClearFrontInv))]
        static class FrontClear
        {
            static void Prefix(EmporiumEntry __instance, out Disposal __state)
            {
                __state = null;
                if (nightOwner == null || nightOwner != Main.Current || !ReferenceEquals(__instance, EmporiumEntry.Instance)) return;
                __state = Capture("front.clear.start", () =>
                    Disposal.Read(__instance.frontInvinvElement?.childItems.Where(Held).SelectMany(Bundle)));
            }

            static void Postfix(Disposal __state)
            {
                if (__state != null && __state.Owner == nightOwner) __state.Settle("front.clear");
            }
            static void Finalizer(Disposal __state) => __state?.End();
        }

        [HarmonyPatch(typeof(ScavHelper), nameof(ScavHelper.ScavengeDumpingGrounds))]
        static class Scavenging
        {
            internal static List<Merge> For(GameItem item) =>
                search != null && search.Owner == Main.Current && item != null && search.Rolled.ContainsKey(item)
                    ? search.Merges : null;

            static void Prefix(out Search __state) =>
                __state = search = Capture("scavenge.start", () => new Search());

            static void Postfix(Search __state) => Observe("scavenge", b =>
            {
                if (search != __state || __state?.Owner != b) return;
                search = null;
                __state.Receive(b);
            });

            static void Finalizer(Search __state)
            {
                if (search == __state) search = null;
            }
        }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnItemSold))]
        static class Sale
        {
            static void Postfix(GameItem __0, int __1, StoreClient __3) => Observe("sell", b =>
            {
                // SellItem passes the budget-capped receipt before releasing the
                // item. Some story payments deliver stock without a cash sale.
                if (Story.TryHandOver(b, __0, __1, __3)) return;
                if (__3?.identifier == "eleanor4" && __1 == 0)
                {
                    if (__0 == null || !GeneralHelper.IsItemEffectivelyOwned(__0)) return;
                    foreach (var item in Bundle(__0).Distinct().Where(i => GeneralHelper.IsItemEffectivelyOwned(i)))
                    foreach (var part in Components(item))
                        b.Use(b.Id("story.eleanor.food"), part, A.Draw);
                    return;
                }
                if (__3?.identifier == "businessPermitOfficial")
                {
                    foreach (var part in Parts(new[] { __0 })) b.Use(b.Id("permit.delivery"), part, A.Expense);
                    if (__1 != 0) b.Issue(b.Id("permit.cash"), Key(__0));
                    return;
                }
                if(__1==0 && RepeatFreeTrade(b,__0,Kind.Sell)) return;
                var parts=Parts(new[] { __0 });
                // General merchants also take newspapers and tutorial sheets.
                // Apply the same exclusion as Stock(), only to a single free
                // sheet with no inventory basis and no contents to release.
                if(__1==0 && parts.Length==1 && parts[0].Qty==1 && Memorandum(__0) && !b.Lots.ContainsKey(parts[0].Key))
                    b.DeliverPaper(parts[0],InfoSlip(__0));
                else b.Sell(TradeId(b,"RunStats.OnItemSold",__1,true), __1, parts);
                RememberTrade(b,__0,__1,Kind.Sell);
            });
        }

        static void Pay(string source, int value) => Observe(source, b =>
        {
            if (value > 0) b.Post(b.Id(source), A.Expense, A.Cash, value, Flow.Operating);
        });

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnRentPaid))]
        static class Rent { static void Postfix(int __0) => Observe("rent",b=>b.RentPayment(__0)); }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnRentMissed))]
        static class Grace { static void Postfix() => Observe("rent.grace",b=>b.RentGrace(PlayerStore.Instance.temporaryRent)); }

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.Repo))]
        static class Repo
        {
            static void Prefix(out Disposal __state) => __state = Capture("repo.start", () =>
            {
                var stock = Stock();
                return Disposal.Read(stock, stock);
            });
            static void Postfix(Disposal __state) => __state?.Settle("repo");
            static void Finalizer(Disposal __state) => __state?.End();
        }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnServicePaid))]
        static class Service
        {
            static void Postfix(string __0, int __1) => Observe("service", b =>
            {
                // EndNight bills each enabled service ID once per business day.
                // The journal retains these IDs across checkpoint restores.
                if (__1 == 0 && __0 == StoreService.CURRENT_CONVERTER_SERVICE && CurrentConverterHelper.isNightCycle
                    && paidPower == null && quoted?.Cost == 0 && quoted.Current(b)) PaidConverter(b, null, 0);
                if (__1 <= 0) return;
                string id = "service/" + b.Day + "/" + __0;
                if (__0 == StoreService.CURRENT_CONVERTER_SERVICE)
                {
                    int position = b.Journal.Count;
                    b.Power(id, null, __1);
                    if (b.Journal.Count == position + 1 && CurrentConverterHelper.isNightCycle)
                        PaidConverter(b, b.Journal[position], __1);
                }
                else if (__0 == StoreService.POWER_SERVICE) b.Power(id, null, __1);
                else b.Post(id, A.Expense, A.Cash, __1, Flow.Operating);
            });
        }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnWildUpgradeBought))]
        static class Network { static void Postfix(int __0) => Observe("network",b=>VendingLease.NetworkPaid(b,__0)); }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnPermitBought))]
        static class Permit { static void Postfix(int __0) => Pay("permit", __0); }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnInspectorBribe))]
        static class Inspection { static void Postfix(int __0) => Pay("inspection", __0); }

        static void Personal(GameItem item) => Observe("personal", b =>
        {
            if (item != null && GeneralHelper.IsItemEffectivelyOwned(item))
                b.Use(b.Id("personal"), Describe(item), A.Draw);
        });

        [HarmonyPatch(typeof(HealthData), nameof(HealthData.ConsumeImmunivax))]
        static class Injection { static void Postfix(GameItem __0) => Personal(__0); }

        [HarmonyPatch(typeof(HealthData), nameof(HealthData.ConsumeNarcotic), new[] { typeof(GameItem) })]
        static class Dose { static void Postfix(GameItem __0) => Personal(__0); }

        [HarmonyPatch(typeof(StartingPerkContent), nameof(StartingPerkContent.HandleNightEating))]
        static class Meal
        {
            static void Prefix(out Dictionary<GameItem,Part> __state) =>
                __state = Capture("meal.start", () => StartingPerk.IsNightEating()
                    ? Stock().Where(i => StartingPerkContent.GetNightEatingKcal(i) > 0)
                        .ToDictionary(i => i, Describe) : null);
            static void Postfix(Dictionary<GameItem,Part> __state) => Observe("meal", b =>
            {
                if (__state == null || __state.Count == 0) return;
                var after = new HashSet<GameItem>(Stock());
                foreach (var pair in __state)
                {
                    if (after.Contains(pair.Key)) pair.Value.Qty -= Quantity(pair.Key);
                    if (pair.Value.Qty > 0) b.Use(b.Id("meal"), pair.Value, A.Draw);
                }
            });
        }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnStoreBoughtWithCash))]
        static class Property
        {
            static void Postfix(int __0) => Observe("property", b =>
                b.Post("property/"+b.Day, A.Shop, A.Cash, __0, Flow.Investing));
        }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnMortgageTaken))]
        static class Mortgage
        {
            static void Postfix(int __0, int __1) => Observe("mortgage", b =>
            {
                if (__1 > 0) b.Post("mortgage.down/"+b.Day, A.Shop, A.Cash, __1, Flow.Investing);
                if (__0 > __1) b.Post("mortgage.loan/"+b.Day, A.Shop, A.Debt, __0 - __1);
            });
        }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnMortgagePayment))]
        static class Repayment
        {
            static void Postfix(int __0) => Observe("mortgage.payment", b =>
            {
                // PayOffMortgage loops over this same callback, with weeks
                // already decremented. Record the schedule once per instalment.
                var s = PlayerStore.Instance;
                int weeks = s.mortgageWeekLeft;
                if (b.HasPosting("mortgage.principal/"+weeks)) return;
                decimal paid = Principal(s, weeks + 1) - Principal(s, weeks);
                if (paid <= 0 || paid > __0 || paid > -b.Balance(A.Debt))
                {
                    b.Issue(b.Id("mortgage.schedule"));
                    return;
                }
                b.Post("mortgage.principal/"+weeks, A.Debt, A.Cash, paid, Flow.Financing);
                if (__0 > paid) b.Post("mortgage.interest/"+weeks, A.Interest, A.Cash, __0 - paid, Flow.Operating);
            });
        }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnGeorgioLoan))]
        static class Advance
        {
            static void Postfix(int __0) => Observe("advance", b =>
                b.AdvanceGeorgioLoan(__0, PlayerStore.Instance.runStats.georgioLent));
        }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnGeorgioPayback))]
        static class Collection
        {
            static void Postfix(int __0) => Observe("payback", b =>
            {
                var store = PlayerStore.Instance;
                var stats = store.runStats;
                int lent = stats.georgioLent, outstanding = store.loanOfferedToGeorgio;
                // The original finale clears this field after the payment
                // callback. Only use it when the old run statistics were empty
                // and both the tagged ledger and actual receipt corroborate it.
                if (lent == 0 && outstanding > 0 && stats.georgioPaidBack == __0 &&
                    __0 == 4L * outstanding && b.GeorgioPrincipal(b.Day) == outstanding)
                    lent = outstanding;
                b.CollectGeorgioLoan(__0, lent, stats.georgioPaidBack);
            });
        }
    }
}
