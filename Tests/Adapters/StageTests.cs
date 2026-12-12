using System;
using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static ManualRun StageMachine(int? cost = 60)
        {
            var run = new ManualRun(cost);
            run.Body.tags["RUINED_MACHINE_V2_TAG"] = 1;
            run.Body.unitValue = 40;
            return run;
        }

        static GameItem Fixed(ManualRun run, int id = 100)
        {
            var panel = run.Body.children.Add("rm_access_panel", 1, 0, id);
            panel.tags["RUINED_COMPONENT_TAG"] = panel.tags["RUINED_ACCESS_PANEL_TAG"] = 1;
            return panel;
        }

        static object PartStart(ManualRun run, GameItem target, string name = "StageAccess")
        {
            object[] args = {target, run.Tool, null};
            Call(typeof(Economy), name, "Prefix", args);
            target.tags["RUINED_REMOVED_TAG"] = 1;
            return args[2];
        }

        static object Reveal(ManualRun run, string name = "StageInside")
        {
            object[] args = {run.Body, null};
            Call(typeof(Economy), name, "Prefix", args);
            run.Body.tags[name == "StageInside" ? "RUINED_MACHINE_REVEALED_TAG" : "RUINED_CACHE_REVEALED_TAG"] = 1;
            return args[1];
        }

        static void StageEnd(string name, object state, bool completed = true)
        {
            if (completed)
            {
                Call(typeof(Economy), name, "Postfix", state);
                Call(typeof(Economy), name, "Postfix", state);
            }
            Call(typeof(Economy), name, "Finalizer", state);
        }

        static void StageReplay()
        {
            var run = StageMachine();
            var b = run.Book;
            var panel = Fixed(run);
            var body = Economy.Key(run.Body);
            var child = run.Body.children.Add("kept", 1, 90, 101);
            Buy(child, 8);
            Economy.Audit(b);
            Check(!b.Lots.ContainsKey(Economy.Key(panel)) && Economy.Parts(new[] {run.Body}).Length == 2
                && b.Balance(A.Suspense) == 0, "installed fixed panels excluded, previously bought contents kept");
            var part = PartStart(run, panel);
            run.Unit("scrap_metal", 5);
            var reveal = Reveal(run);
            var cell = run.Body.children.Add("energy_credit", 1, 9, 102);
            cell.tags[PowerHelper.POWER_SOURCE_ITEM_TAG] = 1;
            cell.charge = 4;
            var module = run.Body.children.Add("system_module_quality", 1, 6, 103);
            Fixed(run, 104);
            StageEnd("StageInside", reveal);
            StageEnd("StageAccess", part);
            Economy.Audit(b);
            var battery = Economy.Key(cell);
            Check(b.Lots[body].Net == 40 && b.Lots[Economy.Key(child)].Net == 8
                && b.Lots["pool/scrap_metal"].Net == 5 && b.Lots[battery].Net == 5
                && b.Lots["power/" + battery].Net == 4 && b.Lots[Economy.Key(module)].Net == 6
                && b.Balance(A.Wip) == 0 && b.Balance(A.Suspense) == 0 && b.Cash == 32
                && b.Journal.Count(e => e.Kind == Kind.Finish) == 1 && b.Journal.Last().Estimated,
                "manual stage folds nested reveal, loose stock, fixed hardware and energy into one allocation");

            cell.MoveTo(Stock);
            module.MoveTo(Stock);
            var prior = b.Journal.Count;
            StageEnd("StageInside", Reveal(run));
            StageEnd("StageAccess", PartStart(run, panel));
            Check(b.Journal.Count == prior, "repeated reveal and removed panel never duplicate a receipt");
            b = Reload(b);
            run.Consume(("junk", 1));
            run.Unit("junk", 3);
            run.End();
            Economy.Audit(b);
            Check(!b.Lots.ContainsKey(body) && b.Lots["pool/junk"].Net == 48
                && b.Lots[battery].Net == 5 && b.Lots["power/" + battery].Net == 4
                && b.Lots[Economy.Key(module)].Net == 6 && b.Lots["pool/scrap_metal"].Net == 5
                && b.Balance(A.Wip) == 0 && b.Balance(A.Suspense) == 0 && b.Cash == Store.playerCash
                && b.Journal.Last().Kind == Kind.Finish, "terminal dismantling after reload consumes only remaining basis and held contents");

            run = StageMachine(50);
            b = run.Book;
            var pack = run.Tool.children.Add("compacted_scrap_metal", 1, 100, 171);
            pack.tags[MaterialCompactorHelper.COMPACTED_TAG] = 1;
            pack.tags["packed"] = 2;
            Buy(pack, 8);
            panel = Fixed(run);
            part = PartStart(run, panel, "StagePanel");
            panel.Destroy();
            run.Unit("scrap_metal", 10, item => pack.tags["packed"]++, true);
            StageEnd("StagePanel", part);
            Economy.Audit(b);
            Check(b.Lots[Economy.Key(pack)].Qty == 3 && b.Lots[Economy.Key(pack)].Net == 18
                && b.Lots[body].Net == 40 && !b.Journal.Any(e=>e.Kind==Kind.Move||e.Kind==Kind.Issue)
                && b.Balance(A.Suspense) == 0, "stage packed unit absorbs its own share, no loose transfer or revaluation of old contents");

            run = StageMachine(0);
            b = run.Book;
            reveal = Reveal(run,"StageCache");
            var reward = run.Body.children.Add("system_module_quality", 1, 10, 201);
            StageEnd("StageCache", reveal);
            Economy.Audit(b);
            Check(b.Lots[Economy.Key(reward)].Net == 0 && b.Lots[body].Net == 0
                && b.Balance(A.Suspense)==0 && !b.Journal.Any(e=>e.Missing),
                "standalone first cache reveal inherits a verified free machine");

            run = StageMachine();
            b = run.Book;
            part = PartStart(run, Fixed(run), "StageSpool");
            run.Unit("wire", 10);
            run.Unit("wire", 10);
            StageEnd("StageSpool",part);
            Economy.Audit(b);
            Check(b.Lots["pool/wire"].Net == 20 && b.Lots[body].Net == 40 && b.Journal.Last().Kind == Kind.Finish,
                "manual wire run counts actual received units, zero-yield rolls are absent");

            run = StageMachine();
            b = run.Book;
            prior = b.Journal.Count;
            part = PartStart(run, Fixed(run), "StageScrew");
            StageEnd("StageScrew",part);
            Check(b.Journal.Count == prior && b.Lots[body].Net == 60,"failed roll leaves machine untouched");

            run = StageMachine();
            b = run.Book;
            part = PartStart(run, Fixed(run));
            run.Unit("scrap_metal", 10, item=>item.Destroy());
            StageEnd("StageAccess", part);
            Check(b.Journal.Last().Kind == Kind.Issue && b.Lots[body].Net == 60 && b.Balance(A.Wip)==0,
                "lost delivery requests review without allocating costs");

            run = StageMachine();
            b = run.Book;
            var old = Stock.Add("system_module_quality", 1, 12, 206);
            Buy(old, 12);
            reveal = Reveal(run);
            old.MoveTo(run.Body.children);
            StageEnd("StageInside", reveal);
            Check(b.Journal.Last().Kind == Kind.Issue && b.Lots[body].Net == 60 && b.Lots[Economy.Key(old)].Net == 12,
                "reinserted stock cannot masquerade as generated loot");
            run = StageMachine();
            b = run.Book;
            b.Lots[body].Missing = true;
            part = PartStart(run, Fixed(run));
            run.Unit("scrap_metal", 10);
            StageEnd("StageAccess",part);
            Check(b.Lots[body].Net == 60 && b.Lots[body].Missing && b.Journal.Last().Kind == Kind.Issue,
                "unresolved machine never converted to a guessed basis");
            run = StageMachine();
            b = run.Book;
            part = PartStart(run, Fixed(run));
            run.Unit("scrap_metal", 10);
            StageEnd("StageAccess",part,false);
            Check(b.Lots[body].Net == 60 && b.Journal.Last().Kind == Kind.Issue,
                "exception finalizer discards incomplete stage");
            run = StageMachine();
            b = run.Book;
            reveal = Reveal(run);
            run.Body.children.Add("unknown_content", 1, 20, 205);
            StageEnd("StageInside", reveal);
            Check(b.Journal.Last().Kind == Kind.Issue && b.Lots[body].Net == 60,
                "unidentified contents do not absorb a share of the machine");

            run = StageMachine();
            b = run.Book;
            run.Body.unitValue = 0;
            panel = Fixed(run);
            part = PartStart(run, panel, "StageWire");
            panel.Destroy();
            run.Unit("wire", 5);
            StageEnd("StageWire", part);
            Check(b.Lots[body].Net == 10 && b.Lots["pool/wire"].Net == 50,
                "remaining machine still has an allocation weight at zero quote");

            run = StageMachine();
            b = run.Book;
            Stock.Add("wire", 1, 5);
            part = PartStart(run, Fixed(run), "StageWire");
            run.Unit("wire", 5);
            StageEnd("StageWire", part);
            Check(b.Lots[body].Net == 60 && b.Journal.Last().Kind == Kind.Issue,
                "unknown opening quantity never averaged into the new unit");

            run = StageMachine();
            b = run.Book;
            panel = Fixed(run);
            Buy(panel, 3);
            Check(Economy.Stock().Contains(panel) && Economy.Parts(new[] {run.Body}).Length == 2,
                "legacy separately recorded fixture stays in the bundle");
            run = StageMachine();
            b = run.Book;
            panel = Fixed(run);
            part = PartStart(run, panel);
            run.Unit("scrap_metal", 5);
            var replacement = Start();
            StageEnd("StageAccess", part);
            Check(b.Lots[body].Net == 60 && replacement.Journal.Count == 1 && !replacement.Lots.Any(),
                "switching books during a stage cannot post to either book");
        }
    }
}
