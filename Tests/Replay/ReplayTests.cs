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
            var first = Save();
            Check(!Mod.Blocked && B.Run == "new-run" && B.First == 1 && B.Journal.Count == 1 &&
                B.Journal[0].Kind == Kind.Opening && !first.ContainsKey("ledger_limit"),
                "initial save carried another run or created a seal");
            Load(1, first, "new-run", slot: 3);
            Check(B.Journal.Count == 1 && B.Cash == 100 && Save()["ledger"] == first["ledger"],
                "initial opening posted twice");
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
            NewGame(later);
            mod.OnDisable();
            Check(B == null, "disable retained a book");
            Console.WriteLine("Replay: save, branch, repair, rollback and retry passed");
        }
    }
}
