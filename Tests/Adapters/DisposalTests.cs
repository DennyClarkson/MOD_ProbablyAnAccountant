using System;
using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static void DisposalReplay()
        {
            object Begin(string patch, params GameItem[] items)
            {
                object[] args = patch == "Theft" ? new object[] { items.FirstOrDefault(), null }
                    : patch == "Seizure" ? new object[] { items.ToList(), null } : new object[] { null };
                Call(typeof(Economy), patch, "Prefix", args);
                return args.Last();
            }

            void Run(string patch, Action change, params GameItem[] items)
            {
                var state = Begin(patch, items);
                try
                {
                    change();
                    Call(typeof(Economy), patch, "Postfix", state);
                    Call(typeof(Economy), patch, "Postfix", state);
                }
                finally { Call(typeof(Economy), patch, "Finalizer", state); }
            }

            var b = Start();
            var a = Paper(2);
            var spare = Paper(4);
            Buy(a, 8);
            Buy(spare, 16);
            Run("Theft", () => { });
            Run("Theft", () => { }, a);
            Run("Seizure", () => a.MoveTo(EmporiumEntry.Instance.hidden), a);
            Run("Trash", () => { });
            Check(b.Journal.Count == 3 && b.Lots["pool/paper"].Qty == 6,
                "null theft, cancelled theft, returned seizure and missing bin post nothing");
            Run("Theft", a.Destroy, a);
            Run("Theft", () => { }, a);
            Economy.Audit(b);
            Check(b.Journal.Count == 4 && b.Journal.Last().Id.StartsWith("theft#") && b.Balance(A.Loss) == 8 &&
                b.Lots["pool/paper"].Net == 16 && b.Lots["pool/paper"].Qty == 4 && b.Cash == 76,
                "duplicate postfix and a second theft of a destroyed object spare the remaining pool");
            Run("Theft", spare.Destroy, spare);
            Check(b.Journal.Count == 5 && b.Lots.Count == 0 && b.Balance(A.Loss) == 24,
                "a different theft from the same pool in the same frame remains independent");

            b = Start();
            a = Paper(1);
            Buy(a, 4);
            Run("Theft", () => { a.Destroy(); a.MoveTo(Stock); }, a);
            Economy.Audit(b);
            Check(b.Journal.Count == 2 && b.Lots["pool/paper"].Qty == 1,
                "a destroyed flag alone cannot write off an object that failed to leave inventory");

            b = Start();
            a = Paper(2);
            b.Gift("free", Economy.Describe(a));
            Run("Seizure", a.Destroy, a);
            Economy.Audit(b);
            b = Reload(b);
            Check(b.Journal.Count == 3 && !b.Journal.Last().Missing && b.Journal.Last().Lines.Count == 0 &&
                b.Journal.Last().Item == "pool/paper ×2" && b.Lots.Count == 0 && b.Balance(A.Loss) == 0,
                "zero-cost confiscation removes quantity once and survives a checkpoint");
            Check(b.Journal[2].ZeroExit && b.TraceCost(2,"pool/paper")==0,
                "a confirmed no-cost seizure can be traced to zero");

            b = Start();
            a = Paper(1);
            b.Gift("free", Economy.Describe(a));
            Run("Theft", a.Destroy, a);
            Economy.Audit(b);
            b = Reload(b);
            Check(b.Journal.Count==3 && b.Journal[2].ZeroExit && b.TraceCost(2,"pool/paper")==0 &&
                b.TraceCost(2,"other")==null && b.Balance(A.Loss)==0 && b.Lots.Count==0,
                "known free theft remains zero without inventing a line or the cost of another item");

            b = Start();
            var root = Stock.Add("case", uniqueId: 13);
            var child = root.children.Add("paper", 3);
            var cell = root.children.Add("battery", value: 10, uniqueId: 14);
            cell.charge = 6;
            var returned = root.children.Add("stamp", uniqueId: 15);
            var foreign = root.children.Add("foreign");
            var low = Stock.Add("spare");
            low.tags["low-level"] = 1;
            Buy(root, 7);
            Buy(child, 12);
            Buy(returned, 5);
            Buy(low, 2);
            Store.playerCash -= 10;
            b.Buy("cell", 10, Economy.Components(cell).ToArray());
            Run("Seizure", () => {
                returned.MoveTo(EmporiumEntry.Instance.offsite);
                child.Destroy();
                root.Destroy();
            }, root, root, child, low, foreign);
            Economy.Audit(b);
            Check(b.Journal.Count(e => e.Id.StartsWith("seizure#")) == 4 && !b.Journal.Any(e => e.Missing) &&
                b.Lots.Count == 2 && b.Lots[Economy.Key(returned)].Net == 5 && b.Lots[Economy.Key(low)].Net == 2 &&
                b.Balance(A.Energy) == 0 && b.Balance(A.Loss) == 29 && b.Cash == 64,
                "overlapping seizure roots lose the case, paper, battery and energy once, keeping returned and exempt items");

            b = Start();
            a = Paper(3);
            spare = Paper(2);
            Buy(a, 12);
            Buy(spare, 8);
            Run("Seizure", () => { a.Destroy(); spare.unitCount += 3; }, a);
            Check(b.Journal.Count == 3 && b.Lots["pool/paper"].Qty == 5,
                "a full return through a different stack cancels a seizure");
            Run("Seizure", () => { spare.Destroy(); Paper(2); }, spare);
            Economy.Audit(b);
            Check(b.Journal.Count == 4 && b.Lots["pool/paper"].Qty == 2 && b.Lots["pool/paper"].Net == 8 &&
                b.Balance(A.Loss) == 12, "a partial return leaves only the pool's net decrease as a loss");

            b = Start();
            var bin = EmporiumEntry.Instance.trashcan = new GameInventory().Add("trashcan");
            a = bin.children.Add("paper", 2);
            spare = bin.children.Add("paper", 4);
            Buy(a, 8);
            Buy(spare, 16);
            Run("Trash", () => spare.MoveTo(Stock));
            Check(b.Journal.Count == 3 && b.Lots["pool/paper"].Qty == 6,
                "items kept in or recovered from the bin remain on the books");
            Run("Trash", a.Destroy);
            Run("Repo", () => spare.MoveTo(EmporiumEntry.Instance.offsite));
            Economy.Audit(b);
            Check(b.Journal.Count == 4 && b.Balance(A.Loss) == 8 && b.Journal.Last().Id.StartsWith("trash#"),
                "confirmed trash disposal posts once and a repossession transfer posts nothing");
            Run("Repo", spare.Destroy);
            Check(b.Journal.Count == 5 && b.Balance(A.Loss) == 24 && b.Journal.Last().Id.StartsWith("repo#"),
                "repossession posts once even with a repeated callback");

            b = Start();
            a = Paper(2);
            spare = Paper(4);
            Buy(a, 8);
            Buy(spare, 16);
            Run("Seizure", () => Run("Theft", a.Destroy, a), a);
            Check(b.Journal.Count == 4 && b.Journal.Last().Id.StartsWith("theft#") && b.Balance(A.Loss) == 8,
                "a nested theft already accounts for the same seized stack");
            Run("Repo", () => { b.Use("other", Economy.Describe(spare), A.Expense); spare.Destroy(); });
            Check(b.Journal.Count == 5 && b.Balance(A.Expense) == 16 && b.Balance(A.Loss) == 8,
                "an independent full expense is never relabelled as a repossession loss");

            b = Start();
            a = Paper(2);
            spare = Paper(4);
            Buy(a, 8);
            Buy(spare, 16);
            Run("Seizure", () => { Run("Theft", a.Destroy, a); spare.Destroy(); }, a, spare);
            Economy.Audit(b);
            Check(b.Balance(A.Loss) == 24 && b.Lots.Count == 0 && b.Journal.Count == 5 &&
                b.Journal[3].Id.StartsWith("theft#") && b.Journal[4].Id.StartsWith("seizure#"),
                "nested theft and seizure can take distinct stacks from the same pool");

            b = Start();
            a = Paper(2);
            spare = Paper(4);
            Buy(a, 8);
            Buy(spare, 16);
            Run("Seizure", () => { Run("Theft", a.Destroy, a); spare.Destroy(); }, a);
            Check(b.Balance(A.Loss) == 8 && b.Lots["pool/paper"].Qty == 4,
                "an unrelated disappearance cannot reuse the already posted object");

            b = Start();
            a = Paper(2);
            spare = Paper(4);
            Buy(a, 8);
            Buy(spare, 16);
            Run("Theft", () => { a.Destroy(); Run("Seizure", spare.Destroy, spare); }, a);
            Economy.Audit(b);
            Check(b.Balance(A.Loss) == 24 && b.Lots.Count == 0 && b.Journal.Count == 5 &&
                b.Journal[3].Id.StartsWith("seizure#") && b.Journal[4].Id.StartsWith("theft#"),
                "an outer destruction awaiting its postfix does not block a nested loss from the same pool");

            b = Start();
            a = Paper(2);
            spare = Paper(4);
            Buy(a, 8);
            Buy(spare, 16);
            bool interrupted = false;
            try { Run("Repo", () => Run("Theft", () => throw new InvalidOperationException(), a)); }
            catch (InvalidOperationException) { interrupted = true; }
            Run("Seizure", a.Destroy, a);
            Check(interrupted && b.Journal.Count == 4 && b.Journal.Last().Id.StartsWith("seizure#") &&
                b.Balance(A.Loss) == 8 && b.Lots["pool/paper"].Qty == 4,
                "aborted nested callbacks unwind before another independent loss");

            b = Start();
            a = Paper(2);
            spare = Paper(4);
            Buy(a, 8);
            Buy(spare, 16);
            a.Destroy();
            Run("Theft", spare.Destroy, spare);
            Check(b.Journal.Last().Id.StartsWith("theft.mismatch#") && b.Balance(A.Loss) == 0,
                "an existing inventory shortfall without an enclosing disposal stays under review");

            b = Start();
            a = Paper(2);
            Buy(a, 8);
            Run("Theft", () => { b.Use("partial", new Part("pool/paper", "paper"), A.Expense); a.Destroy(); }, a);
            Check(b.Journal.Last().Id.StartsWith("theft.mismatch#") && b.Journal.Last().Item == "pool/paper" &&
                b.Balance(A.Loss) == 0 && b.Balance(A.Expense) == 4 && b.Lots["pool/paper"].Net == 4,
                "a conflicting partial posting is held for review without a speculative charge");
            b = Start();
            a = Paper(2);
            Buy(a, 8);
            Run("Seizure", () => { a.Destroy(); Store.playerCash--; }, a);
            Check(b.Journal.Last().Id.StartsWith("seizure.mismatch#") && b.Balance(A.Loss) == 0,
                "unexpected cash in a pure loss callback needs review");

            b = Start();
            bin = EmporiumEntry.Instance.trashcan = new GameInventory().Add("trashcan");
            a = bin.children.Add("paper");
            spare = Paper(2);
            Buy(a, 4);
            Buy(spare, 8);
            Run("Trash", () => { a.Destroy(); spare.Destroy(); });
            Check(b.Journal.Last().Id.StartsWith("trash.mismatch#") && b.Balance(A.Loss) == 0,
                "a pool decrease larger than the destroyed bin contents is not assigned to trash");
            b = Start();
            a = Paper(1);
            Buy(a, 4);
            Run("Repo", () => { a.Destroy(); b.Post("unexpected", A.Expense, A.Cash, 1, Flow.Operating); });
            Check(b.Journal.Last().Id.StartsWith("repo.mismatch#") && b.Balance(A.Loss) == 0,
                "an unexpected cash entry on the book blocks an unverified repossession");

            b = Start();
            a = Paper(2);
            Buy(a, 8);
            var unrelated = new GameInventory().Add("paper", 2);
            Run("Theft", unrelated.Destroy, unrelated);
            var other = Stock.Add("foreign").children.Add("paper", 2);
            Run("Seizure", other.Destroy, other);
            Run("Theft", () => a.MoveTo(null), a);
            Check(b.Journal.Count == 2 && b.Balance(A.Loss) == 0,
                "unowned, off-ledger and merely detached objects cannot consume the pool");
            a.MoveTo(Stock);
            Run("Theft", () => { a.Destroy(); Main.Current = new Book("other", 1); }, a);
            Check(b.Journal.Count == 2 && Main.Current.Journal.Count == 0,
                "loss callbacks cannot cross a book change");
            b = Start();
            a = Paper(1);
            Buy(a, 4);
            Run("Repo", () => { a.Destroy(); b.Day++; });
            Check(b.Journal.Count == 2 && b.Balance(A.Loss) == 0, "a stale repossession cannot cross days");

            b = Start();
            a = Paper(1);
            Buy(a, 4);
            Run("Theft", () => { a.Destroy(); Economy.Reset(); }, a);
            Check(b.Journal.Count == 2 && b.Balance(A.Loss) == 0, "a reset invalidates in-flight disposals");
        }
    }
}
