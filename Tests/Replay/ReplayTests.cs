using System;
using System.Linq;
using System.Reflection;
using Data = System.Collections.Generic.Dictionary<string,string>;
using Mod = ProbablyAccountant.Main;

namespace ProbablyAccountant
{
    // Execute the real Main hooks and private Harmony prefixes in game order.
    // Only the host is simulated. Each "save" is a distinct dictionary snapshot.
    internal static class ReplayTests
    {
        static Book B => Mod.Current;
        static Data Active => PlayerStore.Instance.modData;

        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("Replay: " + message + Environment.NewLine + ModLog.LastWarning);
        }

        static void Prefix(string name) => typeof(Mod).GetNestedType(name, BindingFlags.NonPublic)
            .GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);

        static void Load(int day, Data data, string run = "run", int slot = 1)
        {
            PlayerStore.Instance = new PlayerStore();
            Check(B == null, "previous owner's book exposed");
            ModHook.OnGameLoadedInit();
            StoreStation.Day = day;
            PlayerStore.Instance.runID = run;
            PlayerStore.Instance.saveSlotId = slot;
            PlayerStore.Instance.modData = new Data(data);
            ModHook.OnGameLoadedLate();
            Check(B != null && B.Day == day && B.Cash == Economy.Cash, "load day and cash");
        }

        static Data Save()
        {
            Prefix("BeforeSave");
            return new Data(Active);
        }

        static Data Night()
        {
            int day = StoreStation.Day;
            ModHook.OnGoingSleepEarly();
            Prefix("BeforeDay");
            Prefix("BeforeDay"); // duplicate boundary notification
            Check(B.Day == day + 1 && B.Entries(day, day).Count(e => e.Kind == Kind.Seal) == 1,
                "expected a single day seal");
            StoreStation.Day++;
            return Save();
        }

        static void Fill()
        {
            for (int i = 0; i < 1100; i++) B.Post("cost/" + i, A.Expense, A.Payable, 1);
        }

        static void Branches(out Data later)
        {
            Load(5, new Data());
            var early = Save();
            Fill();
            B.Post("sale", A.Receivable, A.Sales, 57);
            later = Night();
            Check(ModHelper.Files.Count > 1 && Save()["ledger"] == later["ledger"], "repeat save");
            Load(5, early);
            Check(!B.IsClosed(5) && B.Balance(A.Payable) == 0, "rollback left future costs");
            B.Post("sale", A.Receivable, A.Sales, 1);
            var other = Night();
            Load(6, later, slot: 2);
            B.Post("sale", A.Receivable, A.Sales, 57);
            Check(B.Balance(A.Sales) == -57 && B.Journal.Count(e => e.Id == "sale") == 1,
                "duplicate event after reload in copied slot");
            Load(6, other);
            Check(B.Balance(A.Sales) == -1 && B.Balance(A.Payable) == 0, "same-day branch collision");
            Load(6, later, "another");
            Check(Mod.Blocked && B.Balance(A.Sales) == 0 && Save()["ledger"] == later["ledger"],
                "foreign run must be read-only");
            Load(6, later);
            Check(!Mod.Blocked && B.Balance(A.Sales) == -57, "read-only flag leaked across runs");
        }

        static void LiquidBranches()
        {
            var jug = new Part("item/21/jug", "jug", 1, 50);
            var bottle = new Part("item/22/wine_bottle", "wine_bottle", 1, 10);
            var fruit = new Part("item/23/berry", "berry", 1, 3);
            Load(28, new Data());
            B.Import(jug, 25, false);
            B.Import(bottle, 12, false);
            B.Import(fruit, 6, false);
            Fill(); // Force external journal chunks shared by both branches.
            Check(B.Pour(jug, bottle, true, 1, 2, 40, null) && B.Tap(jug, false)
                && B.SellWater(jug.Key, 0, 0, 1, 5), "split, dilute and vend before the checkpoint");
            B.GrowInput("farm", 1, null, jug.Key, B.ShellBasis(jug.Key, 0, 0, out _), 1, 4, false);
            var split = Save();
            var start = B.Id("wine.start");
            Check(B.BottleInputs(start, bottle, new[] { fruit }, true)
                && B.BottleInputs(start, bottle, new[] { fruit }, true), "replayed start");
            var batch = Night();
            Load(29, batch);
            Check(B.Lots[bottle.Key].Shell?.Net == 12 && B.Balance(A.Wip) == 30
                && B.Journal.Count(e => e.Id == start) == 1, "month close and reload keep both live batches");
            B.Finish(B.Id("wine.finish"), bottle.Key, bottle);
            B.Sell("future-sale", 0, bottle);
            var sold = Save();
            Load(28, split);
            Check(!B.HasPosting(start) && !B.HasPosting("future-sale") && !B.IsClosed(28)
                && B.Balance(A.Cost) == 2 && B.Balance(A.Wip) == 2 && B.Lots[jug.Key].Net == 11
                && B.Lots[bottle.Key].Net == 22 && B.Lots.ContainsKey(fruit.Key),
                "rollback restores pre-fermentation lots and no later postings");
            Check(B.Pour(bottle, null, false, 1, 1, 0, null), "alternate branch drain");
            var drained = Night();
            Load(29, drained);
            Check(!B.HasPosting("future-sale") && B.Lots[bottle.Key].Net == 12
                && B.Balance(A.Wip) == 2 && Save()["ledger"] == drained["ledger"],
                "alternate branch persists its own shell and journal");
            Load(29, sold);
            Check(!B.Lots.ContainsKey(bottle.Key) && B.Balance(A.Cost) == 28
                && B.HasPosting("future-sale"), "same-day sale branch stays independently readable");
            Load(28, sold);
            Check(!B.HasPosting("future-sale") && !B.Lots.Any() && !Active.ContainsKey("ledger"),
                "future token detached before any batch can be reused");
        }

        static Action LoseBlock(Data data)
        {
            string path = null;
            Storage.Decode(data["ledger"], "run", key => {
                if (path == null) path = key;
                return ModHelper.Files[key];
            });
            var bytes = ModHelper.Files[path];
            ModHelper.Files.Remove(path);
            return () => ModHelper.Files[path] = bytes;
        }

        static void Repair(Data later)
        {
            var repair = LoseBlock(later);
            Load(6, later);
            var same = Save();
            Check(Mod.Blocked && same["ledger"] == later["ledger"], "unreadable pointer lost");
            var stale = Night();
            repair();
            Load(6, same);
            Check(!Mod.Blocked && B.Balance(A.Sales) == -57 && !Save().ContainsKey("ledger_limit"),
                "same-day repair");
            Load(7, stale);
            Check(!Mod.Blocked && B.IsClosed(5) && !B.IsClosed(6) && B.Balance(A.Sales) == 0 &&
                B.Journal.Count(e => e.Id == "sale") == 1 && B.Journal.Count(e => e.Kind == Kind.Gap) == 1,
                "older checkpoint after repair should preserve history and reset balances");
            var resumed = Save();
            Load(7, resumed);
            Check(!resumed.ContainsKey("ledger_limit") && B.Journal.Count(e => e.Kind == Kind.Gap) == 1,
                "duplicate gap on reload");
        }

        static void Future(Data later)
        {
            var repair = LoseBlock(later);
            Load(5, later);
            B.Post("other", A.Receivable, A.Sales, 1);
            var caughtUp = Night();
            Load(6, caughtUp);
            var past = Night();
            Check(caughtUp["ledger"] == later["ledger"] && past["ledger"] == later["ledger"] &&
                caughtUp["ledger_limit"] == past["ledger_limit"], "first failure day moved");
            repair();
            var mark = caughtUp["ledger_limit"];
            foreach (var broken in new[] { "", mark + "x", "!" + mark.Substring(1),
                mark.Replace(".5.", ".6."), "v2." + (mark[3] == 'a' ? "b" : "a") + mark.Substring(4) })
            {
                Load(6, new Data(caughtUp) { ["ledger_limit"] = broken });
                Check(Mod.Blocked && !B.IsClosed(5) && !B.Journal.Any(e => e.Id == "sale"),
                    "corrupt recovery limit revived a branch at catch-up");
                var locked = Night();
                Check(Mod.Blocked && locked["ledger"] == later["ledger"] && locked["ledger_limit"] == broken,
                    "corrupt limit or original pointer changed on save");
                Load(7, locked);
                Check(Mod.Blocked && B.Balance(A.Sales) == 0 && !B.Journal.Any(e => e.Id == "sale"),
                    "unreadable recovery limit revived a branch after catch-up");
            }
            Load(6, new Data(later) { ["ledger_limit"] = Storage.RecoveryMark("other", 5) });
            Check(!Mod.Blocked && B.Balance(A.Sales) == -57 && !Save().ContainsKey("ledger_limit"),
                "another token's valid limit blocked an independent checkpoint");
            foreach (var data in new[] { caughtUp, past })
            {
                Load(data == caughtUp ? 6 : 7, data);
                Check(Mod.Blocked && !Active.ContainsKey("ledger") && !B.IsClosed(5) &&
                    !B.Journal.Any(e => e.Id == "sale"), "repaired future branch became eligible");
            }
            Fill();
            ModHelper.DropWrites = true;
            var failed = Night();
            ModHelper.DropWrites = false;
            Check(Mod.Blocked && !failed.ContainsKey("ledger"), "write failure reattached future branch");
            var retry = Save();
            Check(!Mod.Blocked && retry.ContainsKey("ledger") && !retry.ContainsKey("ledger_limit"),
                "retry failed to publish new branch");
            Load(8, retry);
            Check(B.IsClosed(7) && !B.Journal.Any(e => e.Id == "sale"), "future sale after retry");
            Load(6, later);
            Check(!Mod.Blocked && B.Balance(A.Sales) == -57, "independent original backup damaged");
        }

        static void GuardedRetry(Data later)
        {
            // Both ways to unlink the verified future token fail. The cutoff
            // must already be in the save before trying to publish a new branch.
            ModHelper.DropRemovals = true;
            ModHelper.DropKeys.Add("ledger");
            Load(5, later);
            var failed = Night();
            Check(Mod.Blocked && failed["ledger"] == later["ledger"] &&
                Storage.RecoveryDay(failed["ledger"], failed["ledger_limit"], 6) == 5,
                "failed detach and pointer write lost the cutoff");
            Load(6, failed);
            Check(Mod.Blocked && !B.IsClosed(5) && B.Balance(A.Sales) == 0, "attached future at catch-up");
            for (int i = 0; i < 1100; i++) B.Post("replacement/" + i, A.Expense, A.Payable, 1);
            B.Post("replacement", A.Receivable, A.Sales, 11);
            ModHelper.DropWrites = true;
            var blocked = Save();
            Check(Mod.Blocked && blocked["ledger"] == later["ledger"] &&
                blocked["ledger_limit"] == failed["ledger_limit"], "failed external write moved the cutoff");
            ModHelper.DropWrites = ModHelper.DropRemovals = false;
            ModHelper.DropKeys.Clear();
            var retry = Save();
            Check(!Mod.Blocked && !retry.ContainsKey("ledger_limit"), "replacement was never published");
            Load(6, retry);
            B.Post("replacement", A.Receivable, A.Sales, 11);
            Check(B.Balance(A.Sales) == -11 && !B.Journal.Any(e => e.Id == "sale"),
                "retry duplicate or original sale leaked");

            // Removal alone fails, setting the key to empty succeeds. A later
            // save failure must remain visible even after restarting the game.
            ModHelper.DropRemovals = true;
            Load(5, later);
            ModHelper.DropKeys.Add("ledger");
            var detached = Night();
            ModHelper.DropKeys.Clear();
            ModHelper.DropRemovals = false;
            Load(6, detached);
            Check(Mod.Blocked && B.Journal.Any(e => e.Kind == Kind.Issue) && B.Balance(A.Sales) == 0,
                "detached branch lost its warning after failed write");
            Load(6, later);
            B.Post("again", A.Receivable, A.Sales, 5);
            ModHelper.ThrowAfterLedgerWrite = true;
            var interrupted = Save();
            Check(Mod.Blocked && interrupted["ledger"] == later["ledger"], "interruption lost the previous token");
            Load(6, Save());
            B.Post("again", A.Receivable, A.Sales, 5);
            Check(!Mod.Blocked && B.Balance(A.Sales) == -62, "same-day interrupted save replay");
        }

        static void BackupLimit(Data later)
        {
            const string primary = "ledger_limit", backup = "ledger_limit_backup";
            var repair = LoseBlock(later);
            ModHelper.DropKeys.Add(primary);
            Load(5, later);
            var guarded = Night();
            Check(Mod.Blocked && guarded["ledger"] == later["ledger"] && !guarded.ContainsKey(primary) &&
                Storage.RecoveryDay(later["ledger"], guarded[backup], 6) == 5, "fallback cutoff not staged");
            ModHelper.DropKeys.Clear();
            var both = Save();
            Check(both[primary] == guarded[backup], "primary limit did not recover");
            repair();
            var other = Storage.RecoveryMark("other", 4);
            var newer = Storage.RecoveryMark(later["ledger"], 6);
            foreach (var data in new[] { guarded, new Data(both) { [primary] = other },
                new Data(both) { [primary] = newer }, new Data(both) { [backup] = newer } })
            {
                Load(6, data);
                Check(Mod.Blocked && !B.IsClosed(5) && B.Balance(A.Sales) == 0, "earliest limit ignored");
                var clean = Save();
                Check(!clean.ContainsKey(primary) && !clean.ContainsKey(backup), "limits leaked across replacement");
            }
            Load(6, both);
            B.Post("new", A.Receivable, A.Sales, 9);
            ModHelper.ThrowOnRemove = primary;
            var partial = Save();
            ModHelper.ThrowOnRemove = null;
            Check(!Mod.Blocked && partial.ContainsKey(primary) && !partial.ContainsKey(backup) &&
                partial["ledger"] != later["ledger"], "failed cleanup masked a verified checkpoint");
            Load(6, partial);
            Check(!Mod.Blocked && B.Balance(A.Sales) == -9 && !Save().ContainsKey(primary),
                "stale cutoff blocked the replacement or failed to clear on retry");
            Load(6, new Data(later) { [backup] = other });
            Check(!Mod.Blocked && B.Balance(A.Sales) == -57 && !Save().ContainsKey(backup), "stale backup limit");
            Load(6, new Data(later) { [backup] = "broken" });
            Check(Mod.Blocked && Save()["ledger"] == later["ledger"] && Active[backup] == "broken",
                "corrupt backup consumed the original pointer");

            repair = LoseBlock(later);
            ModHelper.DropKeys.UnionWith(new[] { primary, backup, "ledger" });
            ModHelper.DropRemovals = true;
            Load(5, later);
            var unavailable = Night();
            Check(Mod.Blocked && unavailable["ledger"] == later["ledger"] && !unavailable.ContainsKey(primary) &&
                !unavailable.ContainsKey(backup) && ModLog.LastWarning.Contains("Cannot persist"),
                "unavailable dictionary lost the original pointer or failed silently");
            ModHelper.DropKeys.Clear();
            ModHelper.DropRemovals = false;
            var retry = Save();
            repair();
            Load(6, retry);
            Check(Mod.Blocked && !B.IsClosed(5), "retry after dictionary recovery forgot the first failure day");
        }

        static void OwnerSwitch(Data later)
        {
            void Untouched()
            {
                PlayerStore.Instance.modData = new Data(later);
                var saved = Save();
                Check(B == null && saved.Count == later.Count && saved["ledger"] == later["ledger"],
                    "previous owner's pending save changed a different store");
            }
            var repair = LoseBlock(later);
            Load(5, later);
            repair();
            PlayerStore.Instance.saveSlotId++;
            Untouched();
            PlayerStore.Instance.saveSlotId--;
            PlayerStore.Instance.runID = "other";
            Untouched();
            PlayerStore.Instance = new PlayerStore { runID = "run", saveSlotId = 1 };
            Untouched();
            ModHelper.DropRemovals = true;
            ModHelper.DropKeys.Add("ledger");
            Load(5, later);
            ModHelper.DropRemovals = false;
            ModHelper.DropKeys.Clear();
            PlayerStore.Instance = new PlayerStore { runID = "run", saveSlotId = 1 };
            Untouched();
            Prefix("NewRun");
            PlayerStore.Instance = new PlayerStore { runID = "run", saveSlotId = 1 };
            Untouched();
            Load(6, later);
            Check(!Mod.Blocked && B.Balance(A.Sales) == -57, "owner switch damaged original history");
        }

        static bool SameData(Data left, Data right) => left.Count == right.Count &&
            left.All(pair => right.TryGetValue(pair.Key, out var value) && pair.Value == value);

        static void ReadFailures(Data later)
        {
            const string primary = "ledger_limit", backup = "ledger_limit_backup";
            // Older saves have an unchecked digest.day marker and may lack a runID.
            var oldLimit = Storage.RecoveryMark(later["ledger"], 5).Substring(3, 66);
            Load(6, new Data(later) { [primary] = oldLimit });
            Check(Mod.Blocked && !B.HasPosting("sale"), "legacy limit did not isolate a future branch");
            Load(5, new Data(), run: "", slot: 2);
            B.Post("legacy", A.Receivable, A.Sales, 10);
            var legacy = Save();
            Load(5, legacy, run: "", slot: 3);
            Check(Mod.Blocked && !B.HasPosting("legacy") && Save()["ledger"] == legacy["ledger"],
                "legacy slot identity leaked across slots");
            Load(5, legacy, run: "", slot: 2);
            B.Post("legacy", A.Receivable, A.Sales, 10);
            Check(!Mod.Blocked && B.Balance(A.Sales) == -10, "legacy reload duplicated a sale");

            foreach (var key in new[] { primary, backup })
            {
                ModHelper.ThrowGet = key;
                Load(5, later);
                Check(Mod.Blocked && Active["ledger"] == later["ledger"] &&
                    Active[key == primary ? backup : primary] == Storage.RecoveryMark(later["ledger"], 5),
                    "one unreadable limit prevented the other from guarding the token");
                ModHelper.ThrowGet = null;
                var guarded = Night();
                Load(6, guarded);
                Check(Mod.Blocked && !B.HasPosting("sale"), "temporary read failure revived a future sale");

                ModHelper.ThrowGet = key;
                ModHelper.DropKeys.UnionWith(new[] { primary, backup });
                Load(5, later);
                var failed = Night();
                Check(SameData(failed, later) && Mod.Blocked, "simultaneous read/write failure lost the pointer");
                ModHelper.ThrowGet = null;
                ModHelper.DropKeys.Clear();
                var retry = Save();
                Check(retry[primary] == Storage.RecoveryMark(later["ledger"], 5),
                    "retry used the catch-up date instead of the first failed read");
                Load(6, retry);
                Check(Mod.Blocked && !B.HasPosting("sale"), "retry after a failed read revived a future sale");

                foreach (var value in new string[] { null, "", "broken" })
                {
                    var invalid = new Data(later) { [key] = value };
                    Load(6, invalid);
                    Check(Mod.Blocked && !B.HasPosting("sale") && SameData(Save(), invalid),
                        "damaged recovery key was ignored or overwritten");
                }
            }
            ModHelper.ThrowGet = "ledger";
            ModHelper.ThrowGetOnce = true;
            Load(5, later);
            Check(Mod.Blocked && !Active.ContainsKey("ledger"), "transient token read did not retry on load");
            Load(6, Night());
            Check(!B.HasPosting("sale"), "future sale returned after the token read recovered");

            ModHelper.ThrowGet = "ledger";
            Load(5, later);
            var inaccessible=Night();
            Check(Mod.Blocked && !B.HasPosting("sale") && inaccessible["ledger"]==later["ledger"] &&
                inaccessible[primary]==Storage.RecoveryMark(later["ledger"],5),
                "pin the first date without using an unreadable ledger for transactions");
            ModHelper.ThrowGet = null;
            Load(6,inaccessible);
            Check(Mod.Blocked && !B.HasPosting("sale"),"recovered token returned its future sale");

            ModHelper.ThrowGet="ledger";
            Load(5,later);
            var alternate=new Data(later) { ["ledger"]="pa1i.changed" };
            PlayerStore.Instance.modData=new Data(alternate);
            Check(SameData(Save(),alternate) && B==null,"recovery-only identity modified a replaced token");

            ModHelper.Version="unknown";
            Load(5,later);
            ModHelper.ThrowGet=null;
            ModHelper.Version="1.0.1.5";
            Check(Mod.Blocked && !B.HasPosting("sale") && SameData(Save(), later),
                "unidentified token was used or altered on save");

            foreach (var blank in new[] { new Data(), new Data { ["ledger"] = "" } })
            {
                Load(5, blank);
                var start = Save();
                Load(5, start);
                Check(!Mod.Blocked && B.Journal.Count(e => e.Kind == Kind.Opening) == 1,
                    "missing or blank token did not start exactly one opening");
            }
        }

        static void ConcurrentReplacement(Data later)
        {
            // Simulate a different save taking over the same live dictionary.
            // These are deterministic interleavings, not a Steam integration test.
            void Replace(Data target)
            {
                Active.Clear();
                foreach (var pair in target) Active.Add(pair.Key, pair.Value);
            }
            void Untouched(Data target, string message)
            {
                Check(SameData(Save(), target) && B == null && Mod.Blocked && SameData(Save(), target), message);
            }
            var guarded = new Data(later) { ["ledger_limit"] = Storage.RecoveryMark(later["ledger"], 5) };
            Load(6, new Data());
            B.Post("alternative", A.Receivable, A.Sales, 23);
            var other = Save();
            Load(6, later);
            Replace(other);
            Untouched(other, "same-day branch replacement overwritten");

            Load(6, later);
            Replace(guarded);
            Untouched(guarded, "concurrently tightened cutoff removed");
            Load(5, new Data { ["ledger"] = "pa2i.unknown" });
            Replace(guarded);
            Untouched(guarded, "read-only retry replaced another token's limit");
            Load(6, Active);
            Check(Mod.Blocked && !B.HasPosting("sale"), "foreign retry revived a future sale");

            ModHelper.DropKeys.Add("ledger");
            ModHelper.DropRemovals = true;
            Load(5, later);
            ModHelper.DropKeys.Clear();
            ModHelper.DropRemovals = false;
            Replace(other);
            Untouched(other, "pending detach removed a replacement");

            Load(6, later);
            B.Post("local", A.Receivable, A.Sales, 4);
            ModHelper.OnSet = () => { ModHelper.OnSet = null; Replace(other); };
            Untouched(other, "failed verification rolled back over another writer");

            Load(6, other);
            Fill();
            ModHelper.OnWrite = () => { ModHelper.OnWrite = null; Replace(later); };
            Untouched(later, "file encoding crossed a same-owner branch replacement");
            Load(6, other);
            for (int i = 0; i < 1100; i++) B.Post("different/" + i, A.Expense, A.Payable, 1);
            ModHelper.OnWrite = () => {
                ModHelper.OnWrite = null;
                PlayerStore.Instance = new PlayerStore { runID = "run", saveSlotId = 2, modData = new Data(later) };
            };
            Untouched(later, "file encoding crossed a store switch");
            Load(6, other);
            Check(B.HasPosting("alternative") && !B.HasPosting("sale") && !Mod.Blocked,
                "independent branch unavailable after conflict");
        }

        static void HiddenKeys(Data later)
        {
            // A patched getter can silently return the fallback while the
            // original value remains in the game's backing dictionary.
            ModHelper.HiddenKey = "ledger";
            Load(6, later);
            var saved = Save();
            ModHelper.HiddenKey = null;
            Check(Mod.Blocked && !B.HasPosting("sale") && saved["ledger"] == later["ledger"],
                "hidden token overwritten by a new opening");
            Load(6, saved);
            Check(!Mod.Blocked && B.HasPosting("sale"), "hidden token no longer restorable");

            foreach (var key in new[] { "ledger_limit", "ledger_limit_backup" })
            {
                var guarded = new Data(later) { [key] = Storage.RecoveryMark(later["ledger"], 5) };
                ModHelper.HiddenKey = key;
                Load(6, guarded);
                saved = Save();
                ModHelper.HiddenKey = null;
                Check(Mod.Blocked && !B.HasPosting("sale") && saved[key] == guarded[key] &&
                    saved["ledger"] == later["ledger"], "hidden recovery limit revived a future sale");
                Load(6, saved);
                Check(Mod.Blocked && !B.HasPosting("sale"), "recovered hidden limit lost its original cutoff");
            }
        }

        static void SaveDuringPosting(Data later)
        {
            // Only the partial final chunk changes. A posting during its write
            // would otherwise leave the root count ahead of the block's entries.
            Load(6, later);
            B.Post("before", A.Receivable, A.Sales, 2);
            ModHelper.OnWrite = () => {
                ModHelper.OnWrite = null;
                B.Post("during", A.Receivable, A.Sales, 3);
            };
            var interrupted = Save();
            Check(Mod.Blocked && interrupted["ledger"] == later["ledger"] && B.HasPosting("during"),
                "published an inconsistent block after a posting during the write");
            Load(6, Save());
            Check(!Mod.Blocked && B.Balance(A.Sales) == -62 && B.HasPosting("during") &&
                B.HasPosting("before"), "retry lost or duplicated a posting");
        }

        static void InterruptedClose(Data later)
        {
            Load(6, later);
            ModHook.OnGoingSleepEarly();
            Reader.FailClose = true;
            Prefix("BeforeDay");
            Reader.FailClose = false;
            StoreStation.Day++;
            Load(7, Save());
            Check(!Mod.Blocked && B.IsClosed(6) && B.Balance(A.Sales) == -57,
                "window error suppressed the day seal and following saves");
        }

        static void NewGame(Data later)
        {
            Load(6, later, "another");
            Check(Mod.Blocked, "test requires a previously locked book");
            PlayerStore.Instance = new PlayerStore();
            StoreStation.Day = 1;
            ModHook.OnNewGameStarted("tutorial");
            Prefix("NewRun");
            PlayerStore.Instance.runID = "new-run";
            PlayerStore.Instance.saveSlotId = 3;
            ModHelper.ThrowGet = "probe";
            var first = Save();
            ModHelper.ThrowGet = null;
            Check(!Mod.Blocked && B.Run == "new-run" && B.First == 1 && B.Journal.Count == 1 &&
                B.Journal[0].Kind == Kind.Opening && first.ContainsKey("ledger") && !first.ContainsKey("ledger_limit"),
                "initial save carried another run or created a seal");
            Load(1, first, "new-run", slot: 3);
            Check(B.Journal.Count == 1 && B.Cash == 100 && Save()["ledger"] == first["ledger"],
                "initial opening posted twice");
        }

        static void Settings(Mod mod)
        {
            Load(11, new Data());
            var original = Save();
            int mounts = Entrances.Mounts, saves = ModConfig.Saves;
            Check(Mod.Rate == 12 && !Mod.Impair && !Mod.Desktop && L.Language == "Auto", "initial settings");
            Mod.ChooseLanguage("Auto");
            Mod.ChooseLanguage("invalid");
            Mod.ChooseEntrance(false);
            Mod.ChooseRate(0);
            Mod.ChooseRate(12);
            Mod.ChooseRate(61);
            Mod.ChooseImpairment(false);
            Check(saves == ModConfig.Saves && mounts == Entrances.Mounts && Mod.Rate == 12,
                "inactive choices or invalid inputs wrote config or rebuilt an entrance");
            Mod.ChooseLanguage("English");
            Mod.ChooseEntrance(true);
            Mod.ChooseLanguage("简体中文");
            Check(Mod.Desktop && L.Language == "简体中文" && mounts + 2 == Entrances.Mounts,
                "choosing a desk language rebuilt the books or left stale text");
            Mod.TogglePrint();
            Mod.TogglePrint();
            Mod.ChooseRate(1);
            Mod.ChooseImpairment(true);
            Check(Mod.LargePrint && saves + 7 == ModConfig.Saves, "each changed option saves the config once");
            Check(Mod.Rate == 1 && Mod.Impair && Save()["ledger"] == original["ledger"],
                "preference change must not post before a day closes");
            var later = Night();
            var first = B.LastClose(11).Seal;
            Check(first.Rate == .01m && first.Impairment, "rate and write-downs effective at next close");
            Mod.ChooseRate(60);
            Mod.ChooseImpairment(false);
            Load(12, later);
            Check(B.LastClose(11).Seal.Rate == .01m && B.LastClose(11).Seal.Impairment,
                "restore retains historical rate and policy despite changed preferences");
            Night();
            Check(B.LastClose(12).Seal.Rate == .6m && !B.LastClose(12).Seal.Impairment,
                "new policy belongs to its first close only");
            Load(11, original);
            Check(B.LastClose(11) == null && Mod.Rate == 60 && !Mod.Impair,
                "rolling back a close does not roll back the current global configuration");
            Mod.ChooseRate(Mod.DefaultRate);
            Mod.ChooseEntrance(false);
            mod.OnDisable();
            mod.OnEnable();
            Mod.ChooseLanguage("Auto");
            Check(L.Language == "Auto" && !Mod.Desktop && Mod.Rate == 12, "language after re-enabling");
        }

        public static void Main()
        {
            var mod = new Mod();
            mod.Init(new ModManifest());
            mod.OnEnable();
            Branches(out var later);
            Repair(later);
            Future(later);
            GuardedRetry(later);
            BackupLimit(later);
            OwnerSwitch(later);
            ReadFailures(later);
            ConcurrentReplacement(later);
            HiddenKeys(later);
            SaveDuringPosting(later);
            InterruptedClose(later);
            LiquidBranches();
            NewGame(later);
            Settings(mod);
            mod.OnDisable();
            Check(B == null, "disable retained a book");
            Console.WriteLine("Replay: save, branch, repair, rollback and retry passed");
        }
    }
}
