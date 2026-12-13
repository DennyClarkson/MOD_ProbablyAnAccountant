using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace ProbablyAccountant
{
    // One synchronous RunNight invocation is the observation boundary. Never
    // rerun a recipe, roll a yield, change a tag or attach callbacks to items.
    internal static partial class OtherProduction
    {
        [ThreadStatic] static Batch active;
        internal static bool InBatch => active != null;

        sealed class Batch
        {
            internal Book Book;
            internal GameItem Machine;
            internal GameInventory Input, Output;
            internal bool Recycler, Uncertain, Settled;
            internal string Source, Job;
            internal Dictionary<GameItem, Part[]> Before;
            internal Dictionary<GameItem, decimal> Existing;
            internal readonly Dictionary<GameItem, GameInventory> Overflow = new Dictionary<GameItem, GameInventory>();
            internal GameItem Spilling, Stack;
            internal int StackCount;
            internal Dictionary<string, int> Progress = new Dictionary<string, int>();
            internal Dictionary<string, int> Expected = new Dictionary<string, int>();
            internal NightSalvage Salvage;
            internal int Day;
        }

        static IEnumerable<GameItem> Contents(GameInventory grid) => grid.childItems
            .SelectMany(root => new[] { root }.Concat(root.FindAllChildItems())).Distinct();

        static Batch Begin(GameItem machine, GameInventory input, GameInventory output, bool recycler)
        {
            if (active != null) { active.Uncertain = true; return null; }
            string source = recycler ? "recycle" : "deconstruct";
            return active = Economy.Capture(source + ".before", () =>
            {
                if (input.childItems.Count == 0 || !GeneralHelper.IsItemEffectivelyOwned(machine)) return null;
                var night = recycler ? null : new NightSalvage(input,output);
                return new Batch {
                    Book = Main.Current, Day = Main.Current.Day, Machine = machine, Input = input, Output = output,
                    Salvage = night,
                    Recycler = recycler, Source = source,
                    Job = Main.Current.Id(source + "/batch/" + Economy.Key(machine)),
                    Before = Contents(input).Where(i => GeneralHelper.IsItemEffectivelyOwned(i)
                        && (night == null || !Economy.FixedPanel(i)))
                        .ToDictionary(i => i, i => Economy.Components(i).ToArray()),
                    Existing = output.childItems.ToDictionary(i => i, Economy.Quantity)
                };
            });
        }

        // The actual power meter may run before the first input is removed.
        // Create WIP lazily, only for an observed charge on this machine.
        internal static string PowerJob(Book b, GameItem machine)
        {
            var s = active;
            if (s == null || s.Settled || s.Machine != machine || s.Book != b || s.Day != b.Day) return null;
            if (!b.Lots.ContainsKey(s.Job)) b.Start(b.Id(s.Source + ".power"), s.Job);
            return s.Job;
        }

        static void End(Batch s)
        {
            if (s == null || active != s) return;
            active = null;
            // Failed power checks and empty runs normally produce no entries.
            if (s.Book == Main.Current && s.Day == s.Book.Day && (s.Book.Lots.ContainsKey(s.Job) || !s.Settled && s.Progress.Count != 0))
                Economy.Observe(s.Source + ".aborted", b => Unresolved(b, s));
        }

        static void Unresolved(Book b, Batch s)
        {
            if (b.Lots.TryGetValue(s.Job, out var job))
                b.Use(b.Id(s.Source + ".pending"), new Part(s.Job, job.Type, job.Qty, 1, A.Wip), A.Suspense);
            // The physical residue may have changed. Do not reuse its previous
            // basis if the counter happens to return to the same value later.
            if (s.Recycler)
            {
                string carry = Book.RecyclingPrefix + Economy.Key(s.Machine);
                if (b.Lots.TryGetValue(carry, out var lot))
                    b.Use(b.Id("recycle.pending"), new Part(carry, lot.Type, lot.Qty, 1, A.Wip), A.Suspense);
            }
            b.Issue(b.Id(s.Source + ".review"), s.Job);
        }

        static void Expect(Batch s, string id)
        {
            if (string.IsNullOrEmpty(id)) { s.Uncertain = true; return; }
            s.Expected.TryGetValue(id, out int n);
            s.Expected[id] = n + 1;
        }

        // Both helpers fall back to EmporiumTryAdd on a full output grid.
        // Follow this one object through the synchronous placement, including
        // a hopper or a merge. A same-kind increase elsewhere isn't a receipt.
        static void Receive(Batch s, GameItem item, decimal before)
        {
            if (item.parentInventory == null || item.parentInventory == s.Input ||
                !GeneralHelper.IsItemEffectivelyOwned(item)) { s.Uncertain = true; return; }
            if (item.parentInventory == s.Output) return;
            if (s.Overflow.TryGetValue(item, out var grid))
            {
                if (grid != item.parentInventory) s.Uncertain = true;
                return;
            }
            s.Overflow.Add(item, item.parentInventory);
            if (s.Existing.ContainsKey(item)) s.Uncertain = true;
            else if (before > 0) s.Existing.Add(item, before);
        }

        internal static void BeginSpill(GraphNodeStorage __0, GameItem __1)
        {
            var s = active;
            if (s == null || s.Settled || s.Output != __0 || __1 == null) return;
            if (s.Spilling != null || __1.unitCount != 1 || string.IsNullOrEmpty(__1.identifier) ||
                (s.Salvage?.Pending != __1 && (__1.parentInventory != null ||
                 s.Before.ContainsKey(__1) || !s.Expected.ContainsKey(__1.identifier))))
            { s.Uncertain = true; return; }
            s.Spilling = __1;
        }

        internal static void FinishSpill(GraphNodeStorage __0, GameItem __1)
        {
            var s = active;
            if (s == null || s.Settled || s.Output != __0 || s.Spilling != __1 || __1 == null) return;
            Economy.Observe(s.Source + ".spill", b =>
            {
                if (s.Stack == null) Receive(s, __1, 0);
                else if (__1.unitCount == 0 && __1.parentInventory == null &&
                    s.Stack.unitCount == s.StackCount + 1 && Economy.Key(__1) == Economy.Key(s.Stack))
                    Receive(s, s.Stack, s.StackCount);
                else s.Uncertain = true;
                s.Spilling = s.Stack = null;
            });
        }

        internal static void StackSpill(GameItem __0, GameItem __1)
        {
            var s = active;
            if (s == null || s.Spilling != __0 || __0 == null || s.Settled) return;
            if (s.Stack != null || __1 == null || __0 == __1 || __1.unitCount <= 0 ||
                __0.identifier != __1.identifier) { s.Uncertain = true; return; }
            s.Stack = __1;
            s.StackCount = __1.unitCount;
        }

        static void Settle(Book b, Batch s)
        {
            var remaining = new HashSet<GameItem>(Contents(s.Input));
            var moved = new HashSet<GameItem>(Contents(s.Output));
            if (s.Spilling != null) s.Uncertain = true;
            HashSet<GameItem> owned = null;
            if (s.Overflow.Count != 0)
            {
                owned = new HashSet<GameItem>(Economy.Stock());
                foreach (var pair in s.Overflow)
                    if (pair.Key.parentInventory != pair.Value || !owned.Contains(pair.Key) ||
                        remaining.Contains(pair.Key) || !moved.Add(pair.Key)) s.Uncertain = true;
            }
            var inputs = new List<Part>();
            var outputs = new List<Part>();
            decimal recycled = 0;
            foreach (var pair in s.Before)
            {
                if (moved.Contains(pair.Key)) continue; // an intact, reparented component
                if (s.Salvage?.Repacked.Contains(pair.Key) == true) continue;
                var part = pair.Value[0];
                if (!remaining.Contains(pair.Key))
                {
                    // A mod may have moved the object to a different inventory.
                    // Disappearance from this grid alone does not prove use.
                    if (!(pair.Key is GameItemElement e) || !e.IsDestroyed() || pair.Key.parentInventory != null)
                        s.Uncertain = true;
                    else
                    {
                        inputs.AddRange(pair.Value);
                        // LAST_NIGHT_COUNT counts physical units, not the
                        // separately recorded energy in a consumed cell.
                        recycled += part.Qty;
                    }
                }
                else if (s.Recycler)
                {
                    decimal used = part.Qty - Economy.Quantity(pair.Key);
                    if (used <= 0) continue;
                    if (pair.Value.Length != 1) s.Uncertain = true;
                    part.Qty = used;
                    inputs.Add(part);
                    recycled += used;
                }
            }

            // Count only observed output increases. A pre-existing stack can grow
            // without creating a new object, including compacted material packs.
            foreach (var item in s.Output.childItems.Concat(s.Overflow.Keys))
            {
                if (s.Before.ContainsKey(item) || s.Salvage?.Carried.ContainsKey(item)==true) continue;
                s.Existing.TryGetValue(item, out decimal before);
                decimal made = Economy.Quantity(item) - before;
                if (made == 0) continue;
                if (made < 0 || !GeneralHelper.IsItemEffectivelyOwned(item)) { s.Uncertain = true; continue; }
                string id = MaterialCompactorHelper.KindOfCompacted(item)?.materialId ?? item.identifier;
                if (!s.Expected.TryGetValue(id, out int expected) || made > expected)
                { s.Uncertain = true; continue; }
                s.Expected[id] = expected - (int)made;
                var part = Economy.Describe(item);
                if (s.Salvage != null) part = s.Salvage.Material(item,part,before,made);
                else part.Qty = made;
                if (part == null) { s.Uncertain=true; continue; }
                if (part.Qty > 0) outputs.Add(part);
            }
            if (s.Expected.Values.Any(v => v != 0) || s.Existing.Keys.Any(x => !moved.Contains(x)))
                s.Uncertain = true;
            if (s.Recycler)
            {
                if (recycled != s.Machine.ReadTagInt(RecyclerHelper.LAST_NIGHT_COUNT_INT))
                    s.Uncertain = true;
                if (!s.Uncertain) Progress(b, s, inputs, outputs);
            }
            else if (s.Uncertain || !s.Salvage.Reconcile(s,remaining,moved,inputs,outputs,owned))
                s.Uncertain = true;

            if (s.Uncertain)
            {
                Unresolved(b, s); // physical differences are left to the common inventory audit
                return;
            }
            s.Salvage?.Transfer(b);
            // Stripping an empty stage or moving an already-owned part may
            // leave just the same body without a charge or any new output.
            if (!s.Recycler && inputs.Count == 1 && outputs.Count == 1 &&
                inputs[0].Key == outputs[0].Key && inputs[0].Qty == outputs[0].Qty &&
                !b.Lots.ContainsKey(s.Job)) return;
            b.Start(b.Id(s.Source + ".start"), s.Job, inputs.ToArray());
            b.Finish(b.Id(s.Source + ".finish"), s.Job, outputs.ToArray());
        }

        const decimal Unit = RecyclerHelper.PROGRESS_PER_OUTPUT * RecyclerHelper.PROGRESS_SCALE;

        // SupplyOutputs can initialise a recipe catalogue by creating items.
        // Read only existing progress tags when the recycler is idle or sold.
        internal static decimal? RecyclingProgress(GameItem machine)
        {
            if (machine.identifier != RecyclerHelper.IDENTIFIER || machine.uniqueId <= 0 ||
                !machine.IsTag(RecyclerHelper.RECYCLER_TAG) || machine.modifiedState?.dict == null) return null;
            decimal total = 0;
            foreach (var pair in machine.modifiedState.dict)
            {
                if (!pair.Key.StartsWith(RecyclerHelper.PROGRESS_INT_PREFIX, StringComparison.Ordinal)) continue;
                if (pair.Value == null || pair.Key.Length == RecyclerHelper.PROGRESS_INT_PREFIX.Length) return null;
                int value = pair.Value.GetInt();
                if (value < 0 || value >= Unit) return null;
                total += value;
            }
            return total / Unit;
        }

        internal static void ReviewRecycling(Book b, string key, decimal quantity,
            Dictionary<string, List<GameItem>> groups)
        {
            string body = key.Substring(Book.RecyclingPrefix.Length);
            if (!body.StartsWith("item/", StringComparison.Ordinal) ||
                !body.EndsWith("/" + RecyclerHelper.IDENTIFIER, StringComparison.Ordinal)) return;
            if (!groups.TryGetValue(body, out var items) || items.Count != 1 ||
                !items[0].IsGameItemType(TypeHelper.MACHINE) || Economy.Quantity(items[0]) != 1 ||
                RecyclingProgress(items[0]) != quantity)
                b.ReviewRecycling(body);
        }

        static void Progress(Book b, Batch s, List<Part> inputs, List<Part> outputs)
        {
            string carry = Book.RecyclingPrefix + Economy.Key(s.Machine);
            decimal before = 0, after = 0;
            // FlushOutputs has already initialized these lists. Untouched progress
            // remains in the same machine pool at its prior equivalent quantity.
            foreach (var id in RecyclerHelper.OutputNames.Keys.Concat(RecyclerHelper.SupplyOutputs)
                .Concat(s.Progress.Keys).Distinct())
            {
                int current = RecyclerHelper.GetProgress(s.Machine, id);
                if (!s.Progress.TryGetValue(id, out int initial)) initial = current;
                if (initial < 0 || current < 0) s.Uncertain = true;
                before += initial;
                after += current;
            }
            if ((before > 0 || after > 0) && (s.Machine.uniqueId <= 0 ||
                !Economy.Key(s.Machine).StartsWith("item/", StringComparison.Ordinal)))
                s.Uncertain = true;
            b.Lots.TryGetValue(carry, out var lot);
            // A mid-game installation can see progress without any opening
            // ledger lot. Pass that input to Start as missing, or every future
            // partial run would be rejected until all bars hit zero at once.
            if (lot != null && lot.Qty != before / Unit) s.Uncertain = true;
            if (before > 0) inputs.Add(new Part(carry, carry, before / Unit, 1, A.Wip));
            if (after > 0)
            {
                // A progress bar has no standalone BASE. Retain the equivalent
                // fraction of cost in WIP, but divide the finished share among
                // actual outputs by their own BASE. Never spawn a sample item.
                decimal made = outputs.Sum(p => p.Qty);
                decimal weight = made == 0 ? 1 : outputs.Sum(p => p.Qty * (p.Weight > 0 ? p.Weight : 1)) / made;
                outputs.Add(new Part(carry, carry, after / Unit, weight, A.Wip));
            }
        }

        [HarmonyPatch(typeof(RecyclerHelper), nameof(RecyclerHelper.RunNight))]
        static class Recycle
        {
            static void Prefix(GameItem __0, GameInventory __3, GameInventory __4, out Batch __state)
                => __state = Begin(__0, __3, __4, true);
            static void Finalizer(Batch __state) => End(__state);
        }

        [HarmonyPatch(typeof(DeconstructorHelper), nameof(DeconstructorHelper.RunNight))]
        static class Deconstruct
        {
            static void Prefix(GameItem __0, GameInventory __3, GameGridInventory __4, out Batch __state)
                => __state = Begin(__0, __3, __4, false);
            static void Finalizer(Batch __state) => End(__state);
        }

        [HarmonyPatch(typeof(RecyclerHelper), "SetProgress")]
        static class ProgressChange
        {
            static void Prefix(GameItem __0, string __1)
            {
                var s = active;
                if (s == null || s.Settled || s.Machine != __0 || !s.Recycler) return;
                Economy.Observe("recycle.progress", _ => {
                    if (!s.Progress.ContainsKey(__1)) s.Progress[__1] = RecyclerHelper.GetProgress(__0, __1);
                });
            }
        }

        [HarmonyPatch(typeof(RecyclerHelper), "PlaceOutput")]
        static class RecyclerYield
        {
            static void Prefix(GameInventory __0, string __1)
            {
                if (active != null && active.Output == __0 && active.Recycler) Expect(active, __1);
            }
        }

        [HarmonyPatch(typeof(RecyclerHelper), "PlaceSupplyUse")]
        static class SupplyUse
        {
            static void Prefix(GameInventory __0, string __1)
            {
                // A new whole item is observable. If only an existing item's
                // use count increased, the unmatched expectation blocks posting.
                if (active != null && active.Output == __0 && active.Recycler) Expect(active, __1);
            }
        }

        [HarmonyPatch(typeof(DeconstructorHelper), "PlaceMaterial")]
        static class MaterialYield
        {
            static void Prefix(GameGridInventory __0, string __1)
            {
                if (active != null && active.Output == __0 && !active.Recycler) Expect(active, __1);
            }
        }

        [HarmonyPatch(typeof(DeconstructorHelper), "CarryOut")]
        static class Carried
        {
            static void Prefix(GameItem __0, GameGridInventory __1)
            {
                var s = active;
                if (s?.Salvage == null || s.Settled || s.Output != __1) return;
                Economy.Observe("deconstruct.reveal", b => {
                    if (b != s.Book || !s.Salvage.Capture(s,__0)) s.Uncertain = true;
                });
            }
            static void Postfix(GameItem __0, GameGridInventory __1, bool __result)
            {
                var s = active;
                if (s?.Salvage == null || s.Settled || s.Output != __1) return;
                if (!__result || !s.Salvage.Delivered(s,__0)) s.Uncertain = true;
            }
        }

        [HarmonyPatch(typeof(RuinedMachineHelper), nameof(RuinedMachineHelper.StripNextPart))]
        static class Strip
        {
            static void Prefix(GameItem __0)
            {
                if (active?.Salvage != null && !active.Settled) active.Salvage.Stripped.Add(__0);
            }
        }

        [HarmonyPatch(typeof(MachineHelper), nameof(MachineHelper.OnMachineActioned))]
        static class Completed
        {
            static void Prefix(GameItem __0)
            {
                Economy.WaterComplete(__0);
                MoreProduction.FurnaceComplete(__0);
                var s = active;
                if (s == null || s.Settled || s.Machine != __0 || s.Book != Main.Current || s.Day != s.Book.Day) return;
                s.Settled = true;
                Economy.Observe(s.Source, b => Settle(b, s));
            }
        }
    }
}
