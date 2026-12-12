using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
            internal int Cash;
            internal decimal Posted, Receivable;
            internal bool Settled;
            internal Dictionary<string, Part> Items;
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
            Add("GunOrderData", "OnOrderAccepted", "order.fee", A.Sales);
            Add("StartingPerkContent", "ForceBuyGamblingItem", "forced.purchase", A.Goods,
                new[] { typeof(GameItem), typeof(int) }, "lottery_ticket", "scratcher", "scratcher_stack");
            Add("LouOperativeHelper", "GiveLocker", "lou.locker", A.Other, new[] { typeof(bool) }, "lou_locker");
            Add("LouOperativeHelper", "CollectLocker", "lou.handover", A.Loss, null, "lou_locker");
            Add("LouOperativeHelper", "RemoveTransmitters", "lou.return", A.Loss, null, "republic_transmitter");
            Add("ShareholderHelper", "HandleDividends", "shareholder", A.Other, null,
                "beerCase", "red_beer", "common_ore", "dream_dust", "pink_injector");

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

        static bool SurrendersContainer(Rule rule) =>
            rule.Source == "story.lou.handover" || rule.Source == "story.eleanor.crate";

        static bool GrantOnly(Rule rule) =>
            rule.Source == "story.mentor" || rule.Source == "story.georgio.luck" ||
            rule.Source == "story.supplier" || rule.Source == "story.shareholder" ||
            rule.Source == "story.eleanor.farewell";

        static Dictionary<string, Part> Items(Rule rule, Dictionary<string, Part> prior = null)
        {
            var result = new Dictionary<string, Part>();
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
            foreach (var item in selected)
            foreach (var part in Economy.Components(item))
            {
                if (result.TryGetValue(part.Key, out var old)) old.Qty += part.Qty;
                else result.Add(part.Key, part);
            }
            return result;
        }

        static void Prefix(MethodBase __originalMethod, out Snapshot __state)
        {
            __state = null;
            if (!Rules.TryGetValue(__originalMethod, out var rule)) return;
            __state = Economy.Capture(rule.Source, () => new Snapshot {
                Rule = rule, Owner = Main.Current, Cash = Economy.Cash, Posted = Main.Current.Cash,
                Receivable = rule.Account == A.Receivable ? Main.Current.Balance(A.Receivable) : 0,
                Items = rule.Items.Length == 0 ? null : Economy.Capture(rule.Source + ".items", () => Items(rule))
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
