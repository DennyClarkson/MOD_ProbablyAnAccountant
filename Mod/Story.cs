using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ProbablyAccountant
{
    // Narrow settlement callbacks in build 27316719. No global ModCash/PayMoney patch:
    // the same primitives also settle sales, services, refunds and existing rewards.
    [HarmonyPatch]
    internal static class Story
    {
        sealed class Rule
        {
            internal string Source;
            internal A Account;
            internal string[] Items;
        }

        sealed class Snapshot
        {
            internal Rule Rule;
            internal Book Owner;
            internal int Cash, Position;
            internal decimal Posted, Receivable;
            internal bool Settled;
            internal Dictionary<string, Part> Items;
            internal Transfer Transfer;
            internal WasteReturn Waste;
        }

        sealed class WasteReturn
        {
            internal string Source;
            internal int Expected, Day;
            internal Dictionary<GameItem, Part> Before;
        }

        // A customer can return our other goods from the same box. Freeze the
        // candidates by identity, then check reductions across the entire pool.
        sealed class Transfer
        {
            internal HashSet<GameItem> Owned;
            internal Dictionary<GameItem, Part[]> Candidates;
            internal Dictionary<string, Part> Pools;
            internal Dictionary<string, decimal> Booked;
        }

        static readonly Dictionary<MethodBase, Rule> Rules = new Dictionary<MethodBase, Rule>();
        static bool resolved;

        static void Add(string type, string method, string source, A account, Type[] parameters = null,
            params string[] items)
        {
            try
            {
                // ModReflect restricts the lookup to permitted game code. Use precise
                // signatures, including explicit empty signatures for dialogue actions.
                var target = ModReflect.Target(type, method, parameters ?? Type.EmptyTypes);
                if (target == null) throw new MissingMethodException(type, method);
                Rules.Add(target, new Rule { Source = "story." + source, Account = account, Items = items });
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("CSA skipped " + source + " (" + type + "." + method + ") " + ex.Message);
            }
        }

        [HarmonyPrepare]
        static bool Prepare()
        {
            if (ModHelper.GetGameVersion() != "1.0.1.5") return false;
            if (resolved) return Rules.Count != 0;
            resolved = true;
            Add("AugHelper", "OnGoodKill", "aug.reward", A.Other);
            Add("SerpicoStoryline", "PayGeorgioForFood", "serpico.aid", A.Draw, new[] { typeof(int) });
            Add("StoreClientListMinor", "TakeNuclearWaste", "disposal.service", A.Sales, new[] { typeof(int) },
                "nuclear_waste");
            Add("StoreClientUniqueList+<>c", "<CreateGeorgioNuclearWaste>b__9_0", "waste.georgio", A.Other);
            Add("GunOrderData", "OnOrderAccepted", "order.fee", A.Sales);
            Add("StartingPerkContent", "ForceBuyGamblingItem", "forced.purchase", A.Goods,
                new[] { typeof(GameItem), typeof(int) }, "lottery_ticket", "scratcher", "scratcher_stack");
            Add("LouOperativeHelper", "GiveLocker", "lou.locker", A.Other, new[] { typeof(bool) }, "lou_locker");
            Add("LouOperativeHelper", "CollectLocker", "lou.handover", A.Loss, null, "lou_locker");
            Add("LouOperativeHelper", "RemoveTransmitters", "lou.return", A.Loss, null, "republic_transmitter");
            Add("LouToyBoxHelper", "GiveToyBox", "lou.custody", A.Other);
            Add("LouToyBoxHelper", "CollectBox", "lou.custody.return", A.Loss);
            Add("LouOperativeHelper", "OnMorning", "lou.thanks", A.Other, null, "storage_bay_expansion_kit");
            // Li offers prototypes for sale on his first visit. Only the
            // finale's dialogue start action grants the note and two samples.
            Add("StoreClientListWanted+<>c__DisplayClass36_0", "<CreateWanted6Finale>b__0", "li.finale", A.Other,
                null, "handnote", "pink_alt_injector");
            Add("StoreClientUniqueList+<>c__DisplayClass46_0", "<CreateOfficerLunInspection>b__0", "lun.seizure", A.Loss);
            Add("ShareholderHelper", "HandleDividends", "shareholder", A.Other, null,
                "beerCase", "red_beer", "common_ore", "dream_dust", "pink_injector");

            // The shutter itself delivers tutorial tools. Its other grants have
            // narrower settlement methods, including perks on non-tutorial runs.
            Add("StoreShutterButton", "OnShutterDoorOpenMorning", "tutorial", A.Other);
            Add("StartingPerkContent", "HandleWelfareProgram", "welfare", A.Other, null, "food_stamp");
            Add("StartingPerkContent", "HandleSecretAdmirerOnOpenShutter", "admirer", A.Other, null,
                "galaxy_blend", "large_purple_injector", "black_injector", "topical_bandage_item",
                "cat_bar", "li_eat_snackbar", "scratcher", "pipe_weapon", "shampoo", "pack_condom",
                "red_beer", "soda_red", "toilet_paper", "common_ore", "toothpaste", "small_raw_meat",
                "caffeine_pill", "blood_bag", "tazer", "blue_blood_bag", "salve", "system_capped_neural_core",
                "nutrifruit", "cassette1d", "cassette2d", "cassette3d", "cassette4d", "cassette5d",
                "cassette6d", "cassette7d", "cassette8d", "cassette9d", "cassette10d", "cassette11d",
                "cassette12d", "cassette13d", "cassette14d");
            Add("LotteryHelper", "CheckGamblersCoinReward", "lottery", A.Other, null, "gamblers_coin");
            Add("StoreClientListStory+<>c", "<CreateInventorIntro>b__42_5", "inventor", A.Other, null,
                "energy_credit", "ingot_book", "flux_agent");
            Add("StoreClientListSpec+<>c", "<CreateRetiredJunkerIntro>b__39_0", "junker", A.Other, null,
                "module_extractor", "welder");
            Add("StoreClientListCartel+<>c", "<CreateCartelIntro>b__1_0", "cartel.intro", A.Other, null,
                "dream_cap", "common_chemical");
            Add("StoreClientUniqueList+<>c", "<WildGrandpaCheng>b__95_0", "cheng", A.Other, null, "scav_token");
            Add("StoreClientList+<>c", "<CreateUpperLevelCharity>b__93_0", "charity", A.Other, null,
                "galaxy_blend", "energy_credit", "tazer", "bottled_water", "phagimycin_pill", "hemostatic_bandage_item");

            // The introductory phone calls only queue these couriers. A paid order
            // can offer identical goods, but uses separate callbacks and trade stats.
            Add("StoreClientListSupplier+<>c", "<CreateCourrierBeerFree>b__1_0", "supplier", A.Other, null,
                "beerCase", "red_beer");
            Add("StoreClientListSupplier+<>c", "<CreateCourrierMiningFree>b__3_0", "supplier", A.Other, null,
                "common_ore");
            Add("StoreClientListSupplier+<>c", "<CreateCourrierChemFree>b__5_0", "supplier", A.Other, null,
                "dream_dust");
            Add("StoreClientListSupplier+<>c", "<CreateCourrierPharmaFree>b__7_0", "supplier", A.Other, null,
                "pink_injector");
            Add("StoreClientDialogList+<>c", "<MentorAfterhoursDialog>b__13_0", "mentor", A.Other, null,
                "topical_bandage_item", "fanny_pack");
            // This dialogue can still run with the introduction skipped. The
            // accompanying tutorial page is a zero-value memorandum.
            Add("StoreClientDialogList+<>c", "<MentorShotgunDialog>b__42_1", "mentor", A.Other, null,
                "aug_id_guide");
            Add("StoreClientListStory+<>c", "<CreateMentorClientVisualInspection>b__3_0", "mentor", A.Other, null,
                "cigarette_guide", "cigarette_color", "magnifier");
            Add("StoreClientListStory+<>c", "<CreateMentorDisplayCase>b__5_0", "mentor", A.Other, null,
                "sign_food", "sign_household", "sign_water", "sign_ruined_machine");
            Add("StoreClientUniqueList+<>c", "<CreateGeorgioLuckIntro>b__7_0", "georgio.luck", A.Other, null,
                "liquid_luck");
            Add("StoreClientUniqueList+<>c__DisplayClass11_1", "<CreateGeorgioLoan>b__5", "georgio.loan", A.Receivable,
                null, "scav_token");
            Add("StoreClientUniqueList+<>c__DisplayClass11_1", "<CreateGeorgioLoan>b__7", "georgio.loan", A.Receivable,
                null, "scav_token");

            // The factories run while constructing choices. Only these leaf actions
            // actually settle money, sometimes after another eligibility check.
            Add("PlayerStore+<>c__DisplayClass424_0", "<OnCustomerReported>b__1", "report.fine", A.Expense);
            Add("PlayerStore+<>c__DisplayClass425_0", "<CreateStolenReportReward>b__0", "stolen.reward", A.Other);
            Add("StoreClientDialogList+<>c__DisplayClass23_0", "<SecurityDialogInspectionFine>b__0", "inspection.fine", A.Expense);
            Add("StoreClientDialogList+<>c__DisplayClass23_0", "<SecurityDialogInspectionFine>b__2", "inspection.fine", A.Expense);
            Add("StoreClientListSecurity+<>c", "<GraftFineDialogue>b__5_0", "security.fine", A.Expense);
            Add("StoreClientListSecurity+<>c", "<GraftFineDialogue>b__5_1", "security.fine", A.Expense);
            Add("StoreClientListSpec+<>c", "<CreateBlackmailer>b__45_0", "blackmail", A.Loss);
            Add("StoreClientUniqueList+<>c__DisplayClass3_0", "<CreateGeorgioAssistance>b__4", "georgio.help", A.Expense);
            Add("StoreClientUniqueList+<>c__DisplayClass51_0", "<Eleanor4>b__0", "eleanor.aid", A.Draw);
            Add("StoreClientUniqueList+<>c__DisplayClass74_0", "<CreateEleanorBailOfficer>b__2", "eleanor.bail", A.Draw);
            Add("StoreClientUniqueList+<>c", "<Eleanor8>b__61_2", "eleanor.bounty", A.Other);
            Add("StoreClientUniqueList+<>c__DisplayClass63_0", "<Eleanor9>b__1", "eleanor.farewell", A.Other,
                null, "self_refilling_neuroactive_perfume");
            Add("StoreClientUniqueList+<>c__DisplayClass68_0", "<CreateEleanorUncle>b__3", "eleanor.crate", A.Loss,
                null, "luxury_supply_crate");
            Add("StoreClientUniqueList+<>c__DisplayClass72_1", "<AddEleanorCrateTrap>b__1", "eleanor.crate", A.Loss,
                null, "luxury_supply_crate");
            Add("StoreClientListStory+<>c", "<CreateStoryAppraisalBoard>b__29_0", "appraisal.join", A.Expense,
                null, "hand_guide", "magnifier", "cert1");
            Add("StoreClientListStory+<>c", "<CreateStoryAppraisalBoard2>b__30_0", "appraisal.join", A.Expense,
                null, "hand_guide", "magnifier", "cert1");
            Add("StoreClientListAppraisal+<>c__DisplayClass4_0", "<CreatePromotionOffer>b__0", "appraisal.promotion", A.Expense,
                null, "ribwich_guide", "fuel_guide");
            Add("LouOperativeHelper+<>c__DisplayClass38_0", "<CreateRevealDialogue>b__3", "lou.settle", A.Loss);
            Add("LouOperativeHelper+<>c__DisplayClass61_0", "<CreateOperativeIntro>b__1", "lou.intro", A.Other,
                null, "republic_transmitter");
            Add("StoreClientListWanted+<>c__DisplayClass29_0", "<CreateLouDemandCollect>b__4", "lou.collection", A.Loss);
            Add("StoreClientListCartel+<>c__DisplayClass15_0", "<BuildNextWeekChain>g__PayOut|0", "cartel.stipend",
                A.Other, new[] { typeof(bool) }, "dream_cap", "common_chemical", "chem_module");
            Add("StoreClientListCartel+<>c__DisplayClass5_0", "<CreateCartelHandlerWeekly>b__2", "cartel.delivery",
                A.Cost, null, "dream_dust");
            return Rules.Count != 0;
        }

        [HarmonyTargetMethods]
        static IEnumerable<MethodBase> Targets() => Rules.Keys;

        // A reveal can reuse any of Lou's visits. OnItemBought has already
        // stripped the donation feature from the item, but not from the client.
        static readonly HashSet<string> LouVisits = new HashSet<string> {
            "wanted5", "wanted5morning", "louBombVisit", "louBoxDrop", "louBoxCollect", "louDisguise", "louDemandCollect"
        };
        static readonly ConditionalWeakTable<GameItem, Book> Unnumbered = new ConditionalWeakTable<GameItem, Book>();

        internal static bool TryHandOver(Book b, GameItem item, int cash, StoreClient client)
        {
            if (cash != 0 || client == null ||
                client.clientItemFeatureBuying?.Contains("bribeDonation") != true ||
                ModHelper.GetGameVersion() != "1.0.1.5") return false;
            // The supply visit is voluntary aid, like Eleanor's food. Keep
            // any reward received on a future visit separate from this gift.
            bool aid = client.identifier == "wanted6_supply" &&
                (item?.identifier == "common_chemical" || item?.identifier == "restricted_chemical");
            if (!aid && !LouVisits.Contains(client.identifier)) return false;
            if (item == null || !GeneralHelper.IsItemEffectivelyOwned(item)) return true;
            if (item.uniqueId <= 0 && Unnumbered.TryGetValue(item, out var owner) && owner == b) return true;
            var owned = new[] { item }.Concat(item.FindAllChildItems()).Distinct()
                .Where(i => i != null && GeneralHelper.IsItemEffectivelyOwned(i));
            string source = aid ? "story.li.supply" : "story.lou.goods";
            int index = 0;
            foreach (var part in owned.SelectMany(Economy.Components))
            {
                string id = item.uniqueId > 0 ? source + "/" + b.Day + "/" + item.uniqueId + "/" + index++ : b.Id(source);
                b.Use(id, part, aid ? A.Draw : A.Loss);
            }
            if (item.uniqueId <= 0)
            {
                Unnumbered.Remove(item);
                Unnumbered.Add(item, b);
            }
            return true;
        }

        static bool Inspected(GameItem item)
        {
            if (!item.IsTag("NARCOTIC")) return false;
            var shop = EmporiumEntry.Instance;
            var parent = item.parentInventory;
            return parent != null && (parent == shop.invElement || parent == shop.frontInvinvElement ||
                parent == shop.backInvinvElement || parent == shop.showcaseElement);
        }

        static IEnumerable<GameItem> RootsAndContents(HashSet<GameItem> owned, Func<GameItem, bool> root)
        {
            var selected = new HashSet<GameItem>(owned.Where(root));
            foreach (var item in selected.ToArray()) selected.UnionWith(item.FindAllChildItems().Where(owned.Contains));
            return selected;
        }

        static Transfer BeforeTransfer(Rule rule, Book b)
        {
            if (rule.Source != "story.lun.seizure" && rule.Source != "story.lou.custody" &&
                rule.Source != "story.lou.custody.return") return null;
            var owned = new HashSet<GameItem>(Economy.Stock());
            var transfer = new Transfer { Owned = owned, Booked = b.Lots.ToDictionary(x => x.Key, x => x.Value.Qty) };
            if (rule.Source == "story.lou.custody") return transfer;
            var candidates = rule.Source == "story.lun.seizure" ? RootsAndContents(owned, Inspected)
                : RootsAndContents(owned, item => item.IsTag("LOU_TOY_BOX_TAG"));
            transfer.Candidates = candidates.ToDictionary(i => i, i => Economy.Components(i).ToArray());
            var keys = new HashSet<string>(transfer.Candidates.Keys.Select(Economy.Key));
            transfer.Pools = Group(owned.Where(i => keys.Contains(Economy.Key(i))).SelectMany(Economy.Components));
            return transfer;
        }

        static void AfterTransfer(Snapshot state, Book b)
        {
            var transfer = state.Transfer;
            string source = state.Rule.Source;
            if (Economy.Cash != state.Cash || b.Cash != state.Posted)
            {
                b.Issue(b.Id(source + ".mismatch"));
                return;
            }
            var owned = new HashSet<GameItem>(Economy.Stock());
            bool receipt = source == "story.lou.custody";
            Dictionary<string, Part> changes;
            if (receipt)
            {
                var added = RootsAndContents(owned, i => i.IsTag("LOU_TOY_BOX_TAG") && !transfer.Owned.Contains(i))
                    .Where(i => !transfer.Owned.Contains(i) && (i.IsTag("LOU_TOY_BOX_TAG") || i.IsTag("LOU_TOY_TAG")));
                changes = Group(added.SelectMany(Economy.Components));
            }
            else
            {
                var gone = Group(transfer.Candidates.Where(p => !owned.Contains(p.Key)).SelectMany(p => p.Value));
                var remaining = Group(owned.Where(i => transfer.Pools.ContainsKey(Economy.Key(i))).SelectMany(Economy.Components));
                changes = new Dictionary<string, Part>();
                foreach (var part in Increases(remaining, transfer.Pools))
                {
                    if (gone.TryGetValue(part.Key, out var candidate) && candidate.Qty >= part.Qty)
                        changes.Add(part.Key, part);
                    else b.Issue(b.Id(source + ".mismatch"), part.Key);
                }
            }
            foreach (var part in changes.Values)
            {
                transfer.Booked.TryGetValue(part.Key, out decimal prior);
                decimal posted = (b.Lots.TryGetValue(part.Key, out var lot) ? lot.Qty : 0) - prior;
                if (posted != 0)
                {
                    if (posted != (receipt ? part.Qty : -part.Qty)) b.Issue(b.Id(source + ".mismatch"), part.Key);
                    continue;
                }
                if (receipt) b.Gift(b.Id(source + ".grant"), part);
                else b.Use(b.Id(source), part, A.Loss);
            }
        }

        static bool SurrendersContainer(Rule rule) =>
            rule.Source == "story.lou.handover" || rule.Source == "story.eleanor.crate";

        static bool GrantOnly(Rule rule) =>
            rule.Source == "story.mentor" || rule.Source == "story.georgio.luck" ||
            rule.Source == "story.supplier" || rule.Source == "story.shareholder" ||
            rule.Source == "story.eleanor.farewell" || rule.Source == "story.lou.thanks" ||
            rule.Source == "story.tutorial" || rule.Source == "story.welfare" || rule.Source == "story.admirer" ||
            rule.Source == "story.lottery" || rule.Source == "story.inventor" || rule.Source == "story.junker" ||
            rule.Source == "story.cartel.intro" || rule.Source == "story.cheng" || rule.Source == "story.charity" ||
            rule.Source == "story.li.finale";

        // Restrict the broad morning callback to its own eligible items. Never
        // mutate the registered rule: subsequent days can take a different branch.
        static Rule DeliveryRule(Rule rule)
        {
            switch (rule.Source)
            {
                case "story.tutorial":
                    if (PlayerStore.Instance.skipIntro) return null;
                    int day = StoreStation.GetDayCounter();
                    if (day == 4) return Only(rule, "labeler");
                    if (day == 11 && !StartingPerk.IsBannedCommissary() && !SpecialistHelper.IsInspectionBought())
                        return Only(rule, "stamp_guide", "logo_checker");
                    if (day == 25 && !SpecialistHelper.IsInspectionBought()) return Only(rule, "injector_guide");
                    return null;
                case "story.welfare":
                    return StartingPerk.IsWelfareProgram() && StoreStation.GetDayCounter() % 7 == 1 ? rule : null;
                case "story.admirer":
                    return StartingPerk.IsSecretAdmirer() ? rule : null;
                case "story.lottery":
                    var store = PlayerStore.Instance;
                    return !store.isGamblersCoinRewardGiven && store.scratchersStartedTotal >= 10 ? rule : null;
                case "story.inventor":
                    return PlayerStore.Instance.IsPlayerOwnThisItem("furnace") ? rule : Only(rule, "energy_credit");
                default:
                    return rule;
            }
        }

        static Rule Only(Rule rule, params string[] items) =>
            new Rule { Source = rule.Source, Account = rule.Account, Items = items };

        // OnMorning also runs before Lou's first visit. Skip a full inventory
        // scan until a branch can have an outstanding thank-you delivery.
        static bool WaitingForThanks()
        {
            var data = PlayerStore.Instance.storeClientData;
            return data != null && !data.isLouThankYouGiven &&
                (data.louTrapDay >= 0 || data.louLockerPaidDay >= 0 || data.louDemandDay >= 0);
        }

        // The original leaves inventory. Both pending counts reset even if
        // the replacement does not fit. Neither return pays a second fee.
        static WasteReturn BeforeWaste(string source)
        {
            var data = PlayerStore.Instance.storeClientData;
            if (data == null) return null;
            int expected = source == "story.tutorial" ? data.nuclearWasteLeftOnCounter : data.nuclearWasteDumped;
            if (expected <= 0) return null;
            return new WasteReturn {
                Source = source == "story.tutorial" ? "story.waste.counter" : source,
                Expected = expected, Day = Main.Current.Day,
                Before = Economy.Stock().Where(i => i.identifier == "nuclear_waste").ToDictionary(i => i, Economy.Describe)
            };
        }

        static void AfterWaste(Snapshot state, Book b)
        {
            var waste = state.Waste;
            if (waste.Day != b.Day) return;
            var data = PlayerStore.Instance.storeClientData;
            var after = Economy.Stock().Where(i => i.identifier == "nuclear_waste").ToArray();
            var added = after.Where(i => !waste.Before.ContainsKey(i)).ToArray();
            if (added.Length == 0) return;
            bool cleared = data != null &&
                (waste.Source == "story.waste.counter" ? data.nuclearWasteLeftOnCounter : data.nuclearWasteDumped) == 0;
            if (!cleared
                || state.Cash != Economy.Cash || state.Posted != b.Cash || added.Length > waste.Expected
                || after.Length != waste.Before.Count + added.Length
                || after.Any(i => waste.Before.TryGetValue(i, out var p) &&
                    (Economy.Key(i) != p.Key || Economy.Quantity(i) != p.Qty))
                || after.Where(i => i.uniqueId > 0).GroupBy(i => i.uniqueId).Any(g => g.Count() > 1)
                || added.Any(i => i.parentInventory != EmporiumEntry.Instance.frontInvinvElement ||
                    !i.IsTag("HAZARDOUS_WASTE_TAG") || i.IsTag("BOUGHT_PRICE_TAG") || i.unitValue != 0 ||
                    Economy.Quantity(i) != 1))
            {
                b.Issue(b.Id(waste.Source + ".mismatch"));
                return;
            }
            var prior = Group(waste.Before.Values);
            foreach (var item in Group(added.Select(Economy.Describe)).Values)
            {
                decimal before = prior.TryGetValue(item.Key, out var old) ? old.Qty : 0;
                decimal booked = b.Lots.TryGetValue(item.Key, out var lot) ? lot.Qty : 0;
                if (b.Journal.FindIndex(state.Position, e => Book.Mentions(e, item.Key)) >= 0)
                {
                    if (booked != before + item.Qty) b.Issue(b.Id(waste.Source + ".mismatch"), item.Key);
                }
                else if (booked != before) b.Issue(b.Id(waste.Source + ".mismatch"), item.Key);
                else b.Gift(b.Id(waste.Source + ".grant"), item);
            }
        }

        static bool NestedGrant(Snapshot state, Book b, Part item)
        {
            for (int i = state.Position; i < b.Journal.Count; i++)
            {
                if (!Book.Mentions(b.Journal[i], item.Key)) continue;
                decimal prior = state.Items.TryGetValue(item.Key, out var part) ? part.Qty : 0;
                if (!b.Lots.TryGetValue(item.Key, out var lot) || lot.Qty != prior + item.Qty)
                    b.Issue(b.Id(state.Rule.Source + ".mismatch"), item.Key);
                return true;
            }
            return false;
        }

        static Dictionary<string, Part> Items(Rule rule, Dictionary<string, Part> prior = null)
        {
            var stock = Economy.Stock();
            var selected = new HashSet<GameItem>(stock.Where(x => rule.Items.Contains(x.identifier)));
            if (SurrendersContainer(rule))
            {
                // Include matching pools outside the container on BOTH sides of the
                // comparison. A child returned to stock must not be expensed.
                if (prior == null)
                {
                    foreach (var container in selected.ToArray())
                        selected.UnionWith(container.FindAllChildItems().Intersect(stock));
                    var pools = new HashSet<string>(selected.Select(Economy.Key));
                    selected.UnionWith(stock.Where(i => pools.Contains(Economy.Key(i))));
                }
                else selected.UnionWith(stock.Where(i => prior.ContainsKey(Economy.Key(i))));
            }
            return Group(selected.SelectMany(Economy.Components));
        }

        static Dictionary<string, Part> Group(IEnumerable<Part> parts)
        {
            var result = new Dictionary<string, Part>();
            foreach (var part in parts)
            {
                if (result.TryGetValue(part.Key, out var old)) old.Qty += part.Qty;
                else result.Add(part.Key, part);
            }
            return result;
        }

        static void Prefix(MethodBase __originalMethod, out Snapshot __state)
        {
            __state = null;
            if (!Rules.TryGetValue(__originalMethod, out var registered)) return;
            __state = Economy.Capture(registered.Source, () =>
            {
                var rule = DeliveryRule(registered);
                bool georgio = registered.Source == "story.waste.georgio";
                var waste = georgio || registered.Source == "story.tutorial" ? BeforeWaste(registered.Source) : null;
                if ((rule == null || georgio) && waste == null) return null;
                // A counter return is independent of tutorial day and skipIntro.
                rule = rule ?? registered;
                if (rule.Source == "story.lou.thanks" && !WaitingForThanks()) return null;
                var b = Main.Current;
                return new Snapshot {
                    Rule = rule, Owner = b, Cash = Economy.Cash, Posted = b.Cash, Position = b.Journal.Count,
                    Receivable = rule.Account == A.Receivable ? b.Balance(A.Receivable) : 0,
                    Transfer = BeforeTransfer(rule, b), Waste = waste,
                    Items = rule.Items.Length == 0 ? null : Economy.Capture(rule.Source + ".items", () => Items(rule))
                };
            });
        }

        static void Postfix(Snapshot __state)
        {
            if (__state == null || __state.Settled) return;
            __state.Settled = true;
            Rule rule = __state.Rule;
            Economy.Observe(rule.Source, b =>
            {
                if (!ReferenceEquals(b, __state.Owner)) return;
                if (__state.Waste != null)
                {
                    AfterWaste(__state, b);
                    if (rule.Items.Length == 0) return;
                }
                if (rule.Source == "story.lou.thanks" && !PlayerStore.Instance.storeClientData.isLouThankYouGiven) return;
                if (rule.Source == "story.lottery" && !PlayerStore.Instance.isGamblersCoinRewardGiven) return;
                if (__state.Transfer != null) { AfterTransfer(__state, b); return; }
                decimal change = (decimal)Economy.Cash - __state.Cash;
                decimal booked = b.Cash - __state.Posted;
                if (rule.Account == A.Goods)
                {
                    if (booked != 0 || __state.Items == null) return;
                    var bought = Increases(__state.Items, Items(rule)).ToArray();
                    if (bought.Length > 0 && change <= 0) b.Buy(b.Id(rule.Source), -change, bought);
                    else if (change != 0) b.Issue(b.Id(rule.Source + ".mismatch"));
                    return;
                }
                if (SurrendersContainer(rule) || rule.Source == "story.lou.return" ||
                    rule.Source == "story.cartel.delivery")
                {
                    if (__state.Items == null) return;
                    var after = Items(rule, __state.Items);
                    foreach (var part in Increases(after, __state.Items))
                        b.Use(b.Id(rule.Source), part, rule.Account);
                    return;
                }
                // RunStats.OnGeorgioLoan owns the loan. The outer action can only
                // verify its cash leg and recognize the token delivered afterwards.
                if ((rule.Account == A.Receivable && (change != booked || change > 0 ||
                    b.Balance(A.Receivable) - __state.Receivable != -change)) ||
                    (GrantOnly(rule) && (change != 0 || booked != 0)))
                {
                    b.Issue(b.Id(rule.Source + ".mismatch"));
                    return;
                }
                // Nested postings take priority. A mixed or reversed settlement is
                // unresolved, never booked again as an inferred residual.
                if (change != booked)
                {
                    bool receipt = rule.Account == A.Other || rule.Account == A.Sales;
                    if (booked != 0 || change == 0 || (change > 0) != receipt)
                        b.Issue(b.Id(rule.Source + ".mismatch"));
                    else if (receipt)
                        b.Post(b.Id(rule.Source), A.Cash, rule.Account, change, Flow.Operating);
                    else
                        b.Post(b.Id(rule.Source), rule.Account, A.Cash, -change,
                            rule.Account == A.Draw ? Flow.Financing : Flow.Operating);
                }
                if (__state.Items != null)
                    foreach (var item in Increases(__state.Items, Items(rule)))
                        if (!GrantOnly(rule) || !NestedGrant(__state, b, item))
                            b.Gift(b.Id(rule.Source + ".grant"), item);
            });
        }

        static IEnumerable<Part> Increases(Dictionary<string, Part> before, Dictionary<string, Part> after)
        {
            foreach (var item in after.Values)
            {
                if (before.TryGetValue(item.Key, out var old)) item.Qty -= old.Qty;
                if (item.Qty > 0) yield return item;
            }
        }
    }
}
