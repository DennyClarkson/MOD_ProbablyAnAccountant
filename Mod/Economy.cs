using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace ProbablyAccountant
{
    // These observers use the game's settlement arguments. No game state, tags,
    // callbacks, prices or inventory slots are modified by the accountant.
    internal static class Economy
    {
        internal static int Cash => PlayerStore.Instance.playerCash;

        // All postings are synchronous. No frame queue can outlive a save/load.
        static List<GameItem> wholesale;
        static int wholesalePrice;
        internal static void Reset() { wholesale = null; wholesalePrice = -1; }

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
        internal static string Key(GameItem item)
        {
            if (item.uniqueId == 0 || item.mayStackItemFunc != null || Material(item))
                return "pool/" + item.identifier;
            return "item/" + item.uniqueId + "/" + item.identifier;
        }

        static decimal Base(GameItem item)
        {
            // Same components as GetBaseValue, without charging for children twice.
            decimal value = item.unitValue + (decimal)item.GetComplexeItemValue()
                + item.GetItemMiscValue(false, false, false, false, false)
                + WaterHelper.GetContainerPrice(item);
            return Math.Max(0m, value);
        }

        // A normal battery carries two assets. Its nominal energy contribution
        // is the game's own price component after removing the shell base.
        static int Charge(GameItem item) => item != null && item.IsTag(PowerHelper.POWER_SOURCE_ITEM_TAG)
            && !CurrentConverterHelper.IsCurrentConverter(item) && !HypertechBatteryHelper.IsHypertechBattery(item)
            ? Math.Max(0, item.ReadTagInt(PowerHelper.POWER_SOURCE_ITEM_ENERGY)) : 0;

        static decimal StoredValue(GameItem item) => Charge(item) == 0 ? 0 :
            Math.Max(0m, PowerHelper.GetPowerSourceItemValue(item) - (decimal)item.unitBaseValue);

        static decimal BodyValue(GameItem item) => Math.Max(0m, Base(item) - StoredValue(item));
        static Part Energy(GameItem item, decimal qty) =>
            new Part("power/" + Key(item), item.identifier, qty,
                Math.Max(1m, StoredValue(item)) / Math.Max(1, Charge(item)), A.Energy);

        internal static IEnumerable<Part> Components(GameItem item)
        {
            yield return Describe(item);
            int charge = Charge(item);
            if (charge > 0) yield return Energy(item, charge);
        }

        internal static decimal Quantity(GameItem item) => Math.Max(1,
            item.IsTag(MaterialCompactorHelper.COMPACTED_TAG) ? MaterialCompactorHelper.GetCount(item) : item.unitCount);

        internal static Part Describe(GameItem item)
        {
            var qty = Quantity(item);
            A account = item.IsGameItemType(TypeHelper.MACHINE) ? A.Equipment :
                Material(item) ? A.Raw : A.Goods;
            return new Part(Key(item), item.identifier, qty, BodyValue(item) / qty, account);
        }

        static IEnumerable<GameItem> Bundle(GameItem item)
        {
            yield return item;
            foreach (var child in item.FindAllChildItems())
                if (child != null && child != item) yield return child;
        }

        internal static Part[] Parts(IEnumerable<GameItem> roots) =>
            roots.Where(x => x != null).SelectMany(Bundle).Distinct().SelectMany(Components).ToArray();

        static bool Memorandum(GameItem x) => x.IsGameItemType(TypeHelper.DOCUMENT)
            && x.IsTag(GeneralHelper.IMPORTANT_TAG) && !x.IsTag("BOUGHT_PRICE_TAG") && Base(x) == 0;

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
                && GeneralHelper.IsItemEffectivelyOwned(x) && !Memorandum(x)).Distinct().ToList();
        }

        static decimal Principal(PlayerStore store, int remaining)
        {
            if (remaining <= 0 || store.mortgageTotalWeeks <= 0) return 0;
            return decimal.Round((decimal)store.propertyBoughtAt * remaining / store.mortgageTotalWeeks, 2);
        }

        internal static void Import(Book b)
        {
            var store = PlayerStore.Instance;
            var stats = store.runStats;
            if(store.IsPayingRent()) b.LeaseOpening(store.rentValue,store.temporaryRent);
            if (store.IsPropertyPaid || store.isPayingMortgage)
            {
                decimal price = store.propertyBoughtAt > 0
                    ? (decimal)store.propertyBoughtAt + store.mortgageDownPaid : stats?.storePrice ?? 0;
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
                b.Opening(A.Receivable, stats.georgioLent - stats.georgioPaidBack);
            foreach (var item in Stock())
            {
                var part = Describe(item);
                // A price on a container can include its contents. A split stack
                // can retain the full earlier price. Neither is a reliable unit cost.
                int price = item.IsTag("BOUGHT_PRICE_TAG") ? item.ReadTagInt("BOUGHT_PRICE_TAG") : 0;
                bool actual = price > 0 && part.Qty == 1 && item.mayStackItemFunc == null
                    && item.FindAllChildItems().Count == 0;
                decimal value = actual ? price : Base(item);
                int charge = Charge(item);
                if (charge > 0)
                {
                    decimal energy = Math.Max(1m, StoredValue(item));
                    decimal share = decimal.Round(value * energy / (energy + Math.Max(1m, BodyValue(item))), 2);
                    b.Import(Energy(item, charge), value > 0 ? share : (decimal?)null);
                    b.Import(part, value > 0 ? value - share : (decimal?)null);
                }
                else b.Import(part, value > 0 ? value : (decimal?)null, !actual);
                if (item.IsTag("VENDING_CASH") && item.ReadTagInt("VENDING_CASH") > 0)
                    b.Opening(A.Receivable, item.ReadTagInt("VENDING_CASH"));
            }
        }

        internal static void Audit(Book b)
        {
            var store = PlayerStore.Instance;
            var debt = store.isPayingMortgage ? Principal(store, store.mortgageWeekLeft) : 0;
            if (debt != -b.Balance(A.Debt)) b.Issue(b.Id("mortgage.balance"));
            var groups = Stock().GroupBy(Key).ToDictionary(g => g.Key, g => g.ToList());
            var counts = new Dictionary<string,decimal>();
            b.Nrv.Clear();
            foreach (var pair in groups)
            {
                var key = pair.Key;
                var part = Describe(pair.Value[0]);
                decimal qty = pair.Value.Sum(Quantity);
                counts[key] = qty;
                decimal charge = pair.Value.Sum(i => (decimal)Charge(i));
                if (charge > 0)
                {
                    var energy = Energy(pair.Value[0], charge);
                    counts[energy.Key] = charge;
                    decimal carried = b.Lots.TryGetValue(energy.Key, out var stored) ? stored.Qty : 0;
                    if (charge > carried)
                    {
                        energy.Qty = charge - carried;
                        b.Adjust(b.Id("energy.in"), energy, null);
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
                var lot = pair.Value;
                if (lot.Account == A.Wip || lot.Qty <= 0) continue;
                counts.TryGetValue(pair.Key, out decimal count);
                if (lot.Qty > count)
                {
                    var missing = new Part(pair.Key, lot.Type, lot.Qty - count, 1, lot.Account);
                    b.Use(b.Id("inventory.out"), missing, A.Suspense);
                    b.Issue(b.Id("inventory.reason"), pair.Key);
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
            var job = OtherProduction.PowerJob(b, machine) ?? PrintJob(Key(machine));
            return b.Lots.ContainsKey(job) ? job : null;
        }

        sealed class Feed
        {
            internal string Key;
            internal List<Part> Inputs = new List<Part>();
            internal bool Partial;
        }

        [HarmonyPatch(typeof(MachineProgressHelper), nameof(MachineProgressHelper.ConsumeRequiredAdditionalItems))]
        static class PrintStart
        {
            static void Prefix(GameItem __0, List<GameItem> __1, out Feed __state) =>
                __state = Capture("print.feed", () =>
                {
                    var machine = Host(__0);
                    if (machine == null || !machine.IsTag("PRINTER_TAG")) return null;
                    var feed = new Feed { Key = Key(machine) };
                    foreach (var group in MachineProgressHelper.GetItemsToConsume(__0, __1).GroupBy(x => x))
                    {
                        var item = group.Key;
                        if (MachineProgressHelper.IsRequiredItemCountedInUses(__0, item.identifier))
                        {
                            // A partially consumed tool remains in inventory.
                            feed.Partial = true;
                            continue;
                        }
                        var part = Describe(item);
                        if (item.IsTag(MaterialCompactorHelper.COMPACTED_TAG))
                            part.Qty = Math.Min(part.Qty, group.Count());
                        feed.Inputs.Add(part);
                    }
                    return feed;
                });

            static void Postfix(Feed __state) => Observe("print.start", b =>
            {
                if (__state == null) return;
                string job = PrintJob(__state.Key);
                if (__state.Partial || __state.Inputs.Count == 0) b.Issue(b.Id("print.partial"), job);
                if (__state.Inputs.Count != 0)
                    b.Start(b.Id("print.start"), job, __state.Inputs.ToArray());
            });
        }

        // Called once per FinishPrinting, after the game has built the actual
        // output list, including extra copies. Keep references only until return.
        [HarmonyPatch(typeof(MachinePrinter), nameof(MachinePrinter.StampPrintMaterials))]
        static class PrintOutput
        {
            static void Postfix(GameItem __0, List<GameItem> __1) => Observe("print.output", b =>
            {
                var host = Host(__0);
                if (host == null || !host.IsTag("PRINTER_TAG")) return;
                string job = PrintJob(Key(host));
                if (__1.Count == 0)
                {
                    b.Issue(b.Id("print.unmatched"), job);
                    return;
                }
                b.Finish(b.Id("print.finish"), job, Parts(__1));
            });
        }

        [HarmonyPatch(typeof(MachinePrinter), nameof(MachinePrinter.CancelPrinting))]
        static class PrintCancel
        {
            static void Postfix(GameItem __0) => Observe("print.cancel", b =>
            {
                string job = PrintJob(Key(__0));
                if (b.Lots.TryGetValue(job, out var lot) && lot.Qty > 0)
                    b.Use(b.Id("print.cancel"), new Part(job, lot.Type, lot.Qty, 1, A.Wip), A.Loss);
            });
        }

        [HarmonyPatch(typeof(CurrentConverterHelper), nameof(CurrentConverterHelper.Supply))]
        static class Converter
        {
            static void Prefix(out int __state) => __state = Capture("converter.start", () => Cash);
            static void Postfix(GameItem __0, bool __result, int __state) => Observe("converter", b =>
            {
                // Supply can succeed using only store power or during a night
                // simulation without billing. Count only its local deduction.
                if (!__result || __state <= Cash) return;
                b.Power(b.Id("converter"), PowerDestination(b, __0), (decimal)__state - Cash);
            });
        }

        // Meter the storage tag before and after an actual draw/charge. The
        // caller's requested amount can be capped, denied or supplied for free.
        static int? BeforePower(GameItem item) => Capture<int?>("power.read", () =>
            item != null && GeneralHelper.IsItemEffectivelyOwned(item) && Main.Current.Lots.ContainsKey(Key(item))
                ? Charge(item) : (int?)null);

        static void AfterPower(GameItem item, int? before)
        {
            if (!before.HasValue) return;
            Observe("power.meter", b =>
            {
                int delta = Charge(item) - before.Value;
                if (delta == 0) return;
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
            static void Prefix(GameItem __0, out (int? Charge, Book Owner, int Position) __state)
            {
                var b = Main.Current;
                __state = (BeforePower(__0), b, b?.Journal.Count ?? -1);
            }
            static void Postfix(GameItem __0, bool __result, (int? Charge, Book Owner, int Position) __state)
            {
                if (__state.Owner == null || __state.Owner != Main.Current) return;
                int beforeMeter = __state.Owner.Journal.Count;
                AfterPower(__0, __state.Charge);
                if (__result) MoreProduction.FurnacePowered(__0, __state.Position, beforeMeter);
            }
        }

        [HarmonyPatch(typeof(PowerHelper), nameof(PowerHelper.TryRemoveEnergy))]
        static class GridDraw
        {
            static void Prefix(GameItem __0, out int? __state) => __state = BeforePower(__0);
            static void Postfix(GameItem __0, int? __state) => AfterPower(__0, __state);
        }

        [HarmonyPatch(typeof(PowerHelper), nameof(PowerHelper.RemoveMaxEnergy))]
        static class GridDrain
        {
            static void Prefix(GameItem __0, out int? __state) => __state = BeforePower(__0);
            static void Postfix(GameItem __0, int? __state) => AfterPower(__0, __state);
        }

        [HarmonyPatch(typeof(PowerHelper), nameof(PowerHelper.ChargeBattery), new[] { typeof(GameItem) })]
        static class Recharge
        {
            static void Prefix(GameItem __0, out int? __state) => __state = BeforePower(__0);
            static void Postfix(GameItem __0, int? __state) => AfterPower(__0, __state);
        }

        [HarmonyPatch(typeof(PowerHelper), nameof(PowerHelper.ChargeBattery),
            new[] { typeof(GameItem), typeof(int), typeof(bool) })]
        static class Charger
        {
            static void Prefix(GameItem __0, out int? __state) => __state = BeforePower(__0);
            static void Postfix(GameItem __0, int? __state) => AfterPower(__0, __state);
        }

        [HarmonyPatch(typeof(CraftingRecipe), nameof(CraftingRecipe.Craft))]
        static class Recipe
        {
            sealed class Scope
            {
                public Book Owner;
                public Scope Parent;
                public Dictionary<GameItem,Part> Before;
                public List<Part> Spent=new List<Part>();
            }
            [ThreadStatic] static Scope active;
            internal static bool TrackPower(Book b,GameItem battery,Part charge)
            {
                if(active?.Owner!=b || !active.Before.ContainsKey(battery)) return false;
                active.Spent.Add(charge);
                return true;
            }
            static void Prefix(List<GameItem> __0, out Scope __state)
            {
                __state = Capture("recipe.start", () => new Scope {
                    Parent=active, Owner=Main.Current,
                    Before=__0.Where(x => x != null && GeneralHelper.IsItemOwned(x))
                        .Distinct().ToDictionary(i => i, Describe)
                });
                if(__state!=null) active=__state;
            }
            static void Postfix(Scope __state, List<GameItem> __result) => Observe("recipe", b =>
            {
                if (__state?.Owner!=b || __result == null || __result.Count == 0) return;
                var inputs = new List<Part>(__state.Spent);
                foreach (var pair in __state.Before)
                {
                    var part = pair.Value;
                    part.Qty -= pair.Key.IsTag(MaterialCompactorHelper.COMPACTED_TAG)
                        ? Math.Max(0,MaterialCompactorHelper.GetCount(pair.Key)) : Math.Max(0, pair.Key.unitCount);
                    if (part.Qty > 0) inputs.Add(part);
                }
                // Unknown recipes may use a custom consumption path. Only count
                // items actually delivered, never a preview or a returned tool.
                if (inputs.Count == 0) return;
                var outputs=Parts(__result);
                if(outputs.Length==0) return;
                string job = b.Id("recipe");
                b.Start(b.Id("recipe.start"), job, inputs.ToArray());
                __state.Spent.Clear();
                b.Finish(b.Id("recipe.finish"), job, outputs);
            });
            static void Finalizer(Scope __state)
            {
                if(__state==null) return;
                if(active==__state) active=__state.Parent;
                if(__state.Spent.Count!=0 && Main.Current==__state.Owner)
                    Observe("recipe.unfinished",b=>{
                        foreach(var p in __state.Spent) b.Use(b.Id("recipe.unfinished"),p,A.Expense);
                    });
            }
        }

        // The wholesale checkout rounds the discounted grand total separately
        // from per-item prices. Use the actual price returned to that checkout
        // and only the items confirmed through OnItemBought within its scope.
        [HarmonyPatch(typeof(NegociationUIManager), nameof(NegociationUIManager.OnWholesaleClick))]
        static class Wholesale
        {
            static void Prefix()
            {
                Reset();
                if (Main.Current != null) wholesale = new List<GameItem>();
            }
            static void Postfix() => Observe("wholesale", b =>
            {
                if (wholesale == null || wholesale.Count == 0) return;
                if (wholesalePrice < 0) b.Issue(b.Id("wholesale.price"));
                else b.Buy(TradeId(b,"wholesale",wholesalePrice), wholesalePrice, Parts(wholesale));
            });
            static void Finalizer() => Reset();
        }

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.GetWholesalePrice))]
        static class WholesaleQuote
        {
            static void Postfix(int __result)
            {
                if (wholesale != null && wholesalePrice < 0) wholesalePrice = __result;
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

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnItemBought))]
        static class Purchase
        {
            static void Postfix(GameItem __0, int __1) => Observe("buy", b =>
            {
                if (wholesale != null) wholesale.Add(__0);
                else b.Buy(TradeId(b,"RunStats.OnItemBought",__1), __1, Parts(new[] { __0 }));
            });
        }

        // OnItemsSold is called only by BarterOffer.OnBarterAccepted in this
        // build. Determine both sides from the ownership change, not the quote.
        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.AcceptBarter))]
        static class Barter
        {
            sealed class Exchange
            {
                internal Book Owner;
                internal StoreClient Client;
                internal bool Free;
                internal int Before;
                internal List<GameItem> Items;
            }

            static void Prefix(out Exchange __state) => __state = Capture("barter.start", () =>
            {
                var client = PlayerStore.Instance.currentClientInstance?.GetClientBlueprint();
                if (client == null || client.isBusinessComplete) return null;
                return new Exchange {
                    Owner = Main.Current, Client = client, Free = client.barterOffer?.isFreeReward == true,
                    Before = Cash, Items = Stock()
                };
            });
            static void Postfix(Exchange __state) => Observe("barter", b =>
            {
                if (__state == null || __state.Owner != b || !__state.Client.isBusinessComplete) return;
                var after = Stock();
                var given = __state.Items.Except(after).SelectMany(Components).ToArray();
                var received = after.Except(__state.Items).SelectMany(Components).ToArray();
                // Eleanor, Lou and Serpico use the barter screen to let the player
                // choose a free reward. Browsing an offer never transfers ownership.
                if (__state.Free && given.Length == 0 && received.Length > 0 && Cash == __state.Before)
                {
                    foreach (var part in received) b.Gift(b.Id("barter.reward"), part);
                    return;
                }
                if (__state.Free || given.Length == 0 || received.Length == 0 || Cash != __state.Before)
                {
                    b.Issue(b.Id("barter.partial"));
                    return;
                }
                // Carrying-value exchange, no cash legs. The temporary clearing
                // lot is opened and fully consumed in this same callback.
                string job = b.Id("exchange");
                b.Start(b.Id("barter.out"), job, given);
                b.Finish(b.Id("barter.in"), job, received);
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

        static void Loss(string source, Part[] parts) => Observe(source, b =>
        {
            if (parts == null) return;
            foreach (var part in parts) b.Use(b.Id(source), part, A.Loss);
        });

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.StealItem))]
        static class Theft
        {
            static void Prefix(GameItem __0, out Part[] __state) =>
                __state = Capture("theft.start", () => Parts(new[] { __0 }));
            static void Postfix(Part[] __state) => Loss("theft", __state);
        }

        [HarmonyPatch(typeof(ContrabandHelper), nameof(ContrabandHelper.DisposeContraband))]
        static class Seizure
        {
            static void Prefix(List<GameItem> __0, out Part[] __state) =>
                __state = Capture("seizure.start", () => Parts(ContrabandHelper.GetSeizedItems(__0)));
            static void Postfix(Part[] __state) => Loss("seizure", __state);
        }

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.ClearTrash))]
        static class Trash
        {
            static List<GameItem> Contents() => EmporiumEntry.Instance.trashcan.FindAllChildItems()
                .Where(x => !Memorandum(x)).ToList();
            static void Prefix(out Dictionary<GameItem,Part[]> __state) =>
                __state = Capture("trash.start", () => Contents().Distinct().ToDictionary(i => i, i => Components(i).ToArray()));
            static void Postfix(Dictionary<GameItem,Part[]> __state) => Observe("trash", b =>
            {
                if (__state == null) return;
                foreach (var removed in __state.Keys.Except(Contents()))
                    foreach (var part in __state[removed]) b.Use(b.Id("trash"), part, A.Loss);
            });
        }

        [HarmonyPatch(typeof(ScavHelper), nameof(ScavHelper.ScavengeDumpingGrounds))]
        static class Scavenging
        {
            static void Prefix(out List<GameItem> __state) => __state = Capture("scavenge.start", Stock);
            static void Postfix(List<GameItem> __state) => Observe("scavenge", b =>
            {
                if (__state == null) return;
                foreach (var part in Stock().Except(__state).SelectMany(Components))
                    b.Gift(b.Id("scavenge"), part);
            });
        }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnItemSold))]
        static class Sale
        {
            static void Postfix(GameItem __0, int __1, StoreClient __3) => Observe("sell", b =>
            {
                // SellItem passes the budget-capped receipt before releasing the
                // item. Only Eleanor's zero-budget visit is personal assistance.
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
                b.Sell(TradeId(b,"RunStats.OnItemSold",__1,true), __1, Parts(new[] { __0 }));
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
            static void Prefix(out Dictionary<GameItem,Part[]> __state) =>
                __state=Capture("repo.start",()=>Stock().ToDictionary(x=>x,x=>Components(x).ToArray()));
            static void Postfix(Dictionary<GameItem,Part[]> __state) => Observe("repo",b=>{
                if(__state==null) return;
                var remaining=new HashSet<GameItem>(Stock());
                foreach(var item in __state.Where(x=>!remaining.Contains(x.Key)))
                    foreach(var part in item.Value) b.Use(b.Id("repo"),part,A.Loss);
            });
        }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnServicePaid))]
        static class Service
        {
            static void Postfix(string __0, int __1) => Observe("service", b =>
            {
                // EndNight bills each enabled service ID once per business day.
                // The journal retains these IDs across checkpoint restores.
                if (__1 <= 0) return;
                string id = "service/" + b.Day + "/" + __0;
                if (__0 == StoreService.POWER_SERVICE) b.Power(id, null, __1);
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
                b.Post(b.Id("Georgio.loan"), A.Receivable, A.Cash, __0, Flow.Investing));
        }

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnGeorgioPayback))]
        static class Collection
        {
            static void Postfix(int __0) => Observe("payback", b =>
            {
                decimal repaid = Math.Min(__0, PlayerStore.Instance.runStats.georgioLent);
                if (repaid > 0) b.Post(b.Id("Georgio.principal"), A.Cash, A.Receivable, repaid, Flow.Investing);
                if (__0 > repaid) b.Post(b.Id("Georgio.return"), A.Cash, A.Other, __0 - repaid, Flow.Investing);
            });
        }
    }
}
