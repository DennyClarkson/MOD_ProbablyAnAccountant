using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        sealed class ManualRun
        {
            internal readonly Book Book = Start();
            internal readonly GameItem Tool, Body;
            readonly object[] action, tool;
            internal ManualRun(int? price = 20)
            {
                Tool = Stock.Add("tool");
                Body = Stock.Add("ruined_machine", uniqueId: 91);
                Book.Gift("tool", Economy.Describe(Tool));
                if (price == 0) Book.Gift("machine", Economy.Describe(Body));
                else if (price.HasValue) Buy(Body, price.Value);
                action = new object[] { Body, Tool, null };
                tool = new object[] { Tool, Body, null };
            }
            internal void Begin()
            {
                Call(typeof(MoreProduction), "ToolPack", "Prefix", tool);
                Call(typeof(Economy), "Dismantle", "Prefix", action);
            }
            internal void Plan(params (string, int)[] rows) =>
                Call(typeof(Economy), "DismantlePlan", "Postfix", Body, rows.ToList());
            internal void Consume(params (string, int)[] rows)
            {
                Begin();
                Plan(rows);
                foreach (var item in Body.FindAllChildItems()) item.Destroy();
                Body.Destroy();
            }
            internal GameItem Unit(string id, int value, Action<GameItem> place = null, bool packed = false,
                GameItem existing = null)
            {
                object[] args = { Tool, Stock, id, null };
                Call(typeof(Economy), "DismantleYield", "Prefix", args);
                var item = existing ?? new GameItemElement { identifier = id, unitCount = 1, unitValue = value };
                if (id == "paper") item.mayStackItemFunc = new object();
                object[] absorb = { Tool, item, null };
                Call(typeof(MoreProduction), "Absorb", "Prefix", absorb);
                if (packed)
                {
                    place(item);
                    item.Destroy();
                }
                Call(typeof(MoreProduction), "Absorb", "Postfix", packed, absorb[2]);
                if (!packed)
                {
                    if (place == null) item.MoveTo(Stock);
                    else place(item);
                }
                Call(typeof(Economy), "DismantleYield", "Postfix", args[3]);
                return item;
            }
            internal void End(bool completed = true)
            {
                if (completed)
                {
                    Call(typeof(Economy), "Dismantle", "Postfix", action[2]);
                    Call(typeof(Economy), "Dismantle", "Postfix", action[2]);
                }
                Call(typeof(Economy), "Dismantle", "Finalizer", action[2]);
                Call(typeof(MoreProduction), "ToolPack", "Postfix", tool[2]);
            }
            internal GameItem Pack(int quantity, int value, int uid = 0)
            {
                var pack = Tool.children.Add("wood_pack", 1, value, uid);
                pack.tags[MaterialCompactorHelper.COMPACTED_TAG] = 1;
                pack.tags["packed"] = quantity;
                return pack;
            }
            internal void Review(string label)
            {
                End();
                Check(Book.Journal.Count(e => e.Kind == Kind.Issue) == 1 &&
                    Book.Journal.Last().Id.StartsWith("dismantle.review#") &&
                    Book.Lots[Economy.Key(Body)].Net == 20 && Book.Balance(A.Wip) == 0 &&
                    !Book.Journal.Any(e => e.Kind == Kind.Finish || e.Kind == Kind.Move || e.Kind == Kind.Start),
                    "dismantle review only, " + label);
            }
        }

        static void ManualReceipts()
        {
            var run = new ManualRun(18);
            var b = run.Book;
            var part = run.Body.children.Add("component", uniqueId: 92);
            part.tags["RUINED_COMPONENT_TAG"] = 1;
            Buy(part, 2);
            run.Consume(("junk", 2), ("scrap_metal", 1), ("wire", 1));
            run.Unit("junk", 2);
            run.Unit("junk", 2);
            run.Unit("scrap_metal", 10);
            run.Unit("wire", 6, item => item.MoveTo(EmporiumEntry.Instance.hidden));
            run.End();
            Economy.Audit(b);
            b = Reload(b);
            Check(!b.Lots.ContainsKey(Economy.Key(run.Body)) && !b.Lots.ContainsKey(Economy.Key(part)) &&
                b.Lots["pool/junk"].Qty == 2 && b.Lots["pool/junk"].Net == 4 &&
                b.Lots["pool/scrap_metal"].Net == 10 && b.Lots["pool/wire"].Net == 6 &&
                b.Journal.Count(e => e.Kind == Kind.Start) == 1 && b.Journal.Count(e => e.Kind == Kind.Finish) == 1 &&
                b.Journal.Last().Kind == Kind.Finish && b.Balance(A.Wip) == 0 && b.Balance(A.Suspense) == 0 &&
                b.Cash == 80 && b.Cash == Store.playerCash,
                "dismantle whole machine and destroyed contents, owned spill, duplicate callback and reload");

            run = new ManualRun();
            b = run.Book;
            var old = run.Pack(2, 100, 81);
            Buy(old, 7);
            GameItem fresh = null;
            run.Consume(("wood", 1), ("wood", 3), ("wire", 1));
            for (int i = 0; i < 2; i++)
                run.Unit("wood", 4, item => { old.tags["packed"]++; old.unitValue += item.unitValue; }, true);
            run.Unit("wood", 4, item => fresh = run.Pack(1, item.unitValue, 82), true);
            run.Unit("wood", 4);
            run.Unit("wire", 4);
            run.End();
            Economy.Audit(b);
            Check(b.Lots[Economy.Key(old)].Qty == 4 && b.Lots[Economy.Key(old)].Net == 15 &&
                b.Lots[Economy.Key(fresh)].Net == 4 && b.Lots["pool/wood"].Net == 4 &&
                b.Lots["pool/wire"].Net == 4 && b.Balance(A.Suspense) == 0 &&
                b.Journal.Last().Kind == Kind.Finish && !b.Journal.Any(e => e.Kind == Kind.Move),
                "dismantle old and new packs plus loose fallback use only incoming BASE, no transfer");

            run = new ManualRun(10);
            b = run.Book;
            var stack = Paper(8, 50);
            Buy(stack, 9);
            run.Consume(("paper", 2), ("custom_material", 1));
            for (int i = 0; i < 2; i++)
                run.Unit("paper", 3, item => { MergeStack(item, stack); item.unitValue = 0; });
            run.Unit("custom_material", 4);
            run.End();
            Economy.Audit(b);
            Check(b.Lots["pool/paper"].Qty == 10 && b.Lots["pool/paper"].Net == 15 &&
                b.Lots["pool/custom_material"].Net == 4 && b.Journal.Last().Kind == Kind.Finish,
                "dismantle repeated merges into old stack and a modified yield table");

            run = new ManualRun(0);
            b = run.Book;
            run.Body.children.Add("fixed_component").tags["RUINED_COMPONENT_TAG"] = 1;
            run.Consume(("paper", 2));
            var first = run.Unit("paper", 4);
            run.Unit("paper", 4, item => MergeStack(item, first));
            run.End();
            Economy.Audit(b);
            Check(b.Lots["pool/paper"].Net == 0 && b.Lots["pool/paper"].Qty == 2 &&
                !b.Lots["pool/paper"].Missing && b.Balance(A.Suspense) == 0 && b.Journal.Last().Kind == Kind.Finish,
                "dismantle free machine with newly revealed fixed part stays zero through a product merge");

            run = new ManualRun(null);
            b = run.Book;
            run.Consume(("wire", 1));
            run.Unit("wire", 6);
            run.End();
            Economy.Audit(b);
            Check(b.Lots["pool/wire"].Net == 6 && b.Balance(A.Suspense) == -6 &&
                b.Journal.Last().Kind == Kind.Base && b.Balance(A.Wip) == 0,
                "dismantle unrecorded machine uses incoming BASE, no stranded work");
        }

        static void ManualReviews()
        {
            var run = new ManualRun();
            run.Consume(("wire", 2));
            run.Unit("wire", 4);
            run.Unit("wire", 4, item => item.Destroy());
            run.Review("one loose product destroyed on full storage");
            Economy.Audit(run.Book);
            Check(run.Book.Lots["pool/wire"].Net == 4 && run.Book.Balance(A.Suspense) == 16,
                "partial dismantling audit estimates only the surviving unit");

            run = new ManualRun();
            run.Consume(("wire", 2));
            run.Unit("wire", 4);
            run.Review("missing GiveYield call");

            run = new ManualRun();
            run.Consume(("wood", 1));
            run.Unit("wood", 2, item => { }, true);
            run.Review("claimed packing without a matching increase");

            run = new ManualRun();
            run.Consume(("wood", 1));
            run.Unit("wood", 2, item => run.Pack(2, 4), true);
            run.Review("extra unit in pack");

            run = new ManualRun();
            run.Consume(("wood", 1));
            GameItem pack = null;
            run.Unit("wood", 2, item => pack = run.Pack(1, 2), true);
            pack.MoveTo(Stock);
            run.Review("pack left the tool before settlement");

            run = new ManualRun();
            run.Consume(("wood", 1));
            run.Unit("wood", 2, item => run.Pack(1, 2), true);
            run.Tool.identifier = "foreign";
            run.Review("packed output lost effective ownership after the inner call");

            run = new ManualRun();
            run.Consume(("wood", 1));
            run.Unit("wood", 2, item => run.Pack(1, 2), true);
            run.Tool.MoveTo(new GameInventory());
            run.Review("tool and pack moved outside the stock survey");

            run = new ManualRun();
            pack = run.Pack(1, 2);
            pack.MoveTo(Stock);
            run.Consume(("wood", 1));
            run.Unit("wood", 2, item => pack.MoveTo(run.Tool.children), true);
            run.Review("a pre-existing pack was moved into the tool");

            run = new ManualRun();
            var loose = Stock.Add("wire");
            run.Consume(("wire", 1));
            loose.MoveTo(null);
            run.Unit("wire", 1, existing: loose);
            run.Review("a pre-existing loose unit was recycled as a new receipt");

            run = new ManualRun();
            run.Consume(("wire", 1));
            run.Unit("junk", 4);
            run.Review("another material cannot match the planned yield");

            run = new ManualRun();
            run.Consume(("wire", 1));
            run.Unit("wire", 4);
            run.Unit("wire", 4);
            run.Review("unexpected duplicate delivery");

            run = new ManualRun();
            run.Consume(("custom_material", 2));
            for (int i = 0; i < 2; i++)
                run.Unit("custom_material", 2, existing: new GameItemElement {
                    identifier = "custom_material", unitCount = 1, unitValue = 2, uniqueId = 82
                });
            run.Review("two different outputs claimed the same unique identity");

            run = new ManualRun();
            run.Consume(("wire", 1));
            run.Unit("wire", 4).children.Add("extra");
            run.Review("a mod added unpriced contents to a material");

            run = new ManualRun();
            run.Consume(("wire", 1));
            run.Unit("wire", 4, item => item.MoveTo(Stock.Add("foreign").children));
            run.Review("output held inside a foreign container");

            run = new ManualRun();
            var stack = Paper(3);
            run.Consume(("paper", 1));
            run.Unit("paper", 2, item => { item.Destroy(); stack.unitCount++; });
            run.Review("unrelated growth without merge receipt");

            run = new ManualRun();
            stack = Paper(3);
            run.Consume(("paper", 1));
            run.Unit("paper", 2, item => MergeStack(item, stack));
            stack.MoveTo(null);
            run.Review("merged destination no longer held");

            run = new ManualRun();
            run.Consume(("wire", 1));
            run.Unit("wire", 4, item => item.MoveTo(new GameInventory()));
            run.Review("detached inventory outside owned stock");

            run = new ManualRun();
            var child = run.Body.children.Add("component");
            run.Begin();
            run.Plan(("wire", 1));
            child.MoveTo(Stock);
            run.Body.Destroy();
            run.Unit("wire", 4);
            run.Review("a child was moved intact instead of consumed");
        }

        static void ManualBoundaries()
        {
            var run = new ManualRun();
            int original = run.Book.Journal.Count;
            run.Plan(("wire", 1));
            run.Unit("wire", 4);
            run.Begin();
            run.End();
            Check(run.Book.Journal.Count == original && run.Book.Lots[Economy.Key(run.Body)].Net == 20,
                "dismantle preview, standalone yield and failed eligibility do nothing");

            run = new ManualRun();
            original = run.Book.Journal.Count;
            run.Body.MoveTo(null);
            run.Consume(("wire", 1));
            run.Unit("wire", 4);
            run.End();
            Check(run.Book.Journal.Count == original, "dismantle without an owned input cannot transfer a basis");

            run = new ManualRun();
            run.Begin();
            object[] nested = { run.Body, run.Tool, null };
            Call(typeof(Economy), "Dismantle", "Prefix", nested);
            run.Plan(("wire", 1));
            run.Body.Destroy();
            run.Unit("wire", 4);
            Call(typeof(Economy), "Dismantle", "Postfix", nested[2]);
            Call(typeof(Economy), "Dismantle", "Finalizer", nested[2]);
            run.End();
            Check(run.Book.Journal.Count(e => e.Kind == Kind.Finish) == 1 && run.Book.Lots["pool/wire"].Net == 20,
                "dismantle nested call settles once");

            run = new ManualRun();
            run.Consume(("wire", 1));
            var incoming = run.Unit("wire", 4);
            var b = run.Book;
            b.Start("other.start", "other", Economy.Describe(run.Body));
            b.Finish("other.finish", "other", Economy.Describe(incoming));
            run.End();
            Check(b.Journal.Last().Id == "other.finish" && b.Lots["pool/wire"].Qty == 1,
                "nested production posting blocks a second dismantle settlement");

            run = new ManualRun();
            b = run.Book;
            object[] night = { Stock.Add("deconstructor"), Stock, new GameGridInventory(), null };
            Machine("Deconstruct", "Prefix", night);
            original = b.Journal.Count;
            run.Consume(("wire", 1));
            run.Unit("wire", 4);
            run.End();
            Machine("Deconstruct", "Finalizer", night[3]);
            Check(b.Journal.Count == original, "night batch retains exclusive ownership of dismantle callbacks");

            run = new ManualRun();
            run.Consume(("wire", 1));
            run.End(false);
            Check(run.Book.Journal.Last().Kind == Kind.Issue && run.Book.Balance(A.Wip) == 0,
                "dismantle interrupted after destruction leaves a review and clears the scope");

            run = new ManualRun();
            run.Consume(("wire", 1));
            run.Unit("wire", 4);
            b = Reload(run.Book);
            original = b.Journal.Count;
            run.End();
            Check(b.Journal.Count == original && run.Book.Journal.Count == original,
                "dismantle cannot cross a ledger reload");
        }

        static void ManualDismantlingReplay()
        {
            ManualReceipts();
            ManualReviews();
            ManualBoundaries();
            StageReplay();
        }
    }
}
