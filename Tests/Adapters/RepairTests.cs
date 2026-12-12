using System;
using System.Linq;

namespace ProbablyAccountant
{
    partial class ReactorHelper
    {
        internal const string REACTOR_ID = "makeshift_reactor", INTEGRITY_INT = "integrity", MAX_INTEGRITY_INT = "integrityMax";
        internal const int JUNK_REPAIR = 30, SCRAP_REPAIR = 60, START_INTEGRITY = 100;
        internal static int GetJunkMaxLoss(GameItem item) => Math.Max(0, 5 - item.ReadTagInt("protection"));
    }

    static partial class AdapterTests
    {
        static void RepairsReplay()
        {
            const string uses = UseCountHelper.CURRENT_USE_COUNT_INT, maxUses = UseCountHelper.MAX_USE_COUNT_INT;
            const string hp = ReactorHelper.INTEGRITY_INT, cap = ReactorHelper.MAX_INTEGRITY_INT;
            const string electronic = "common_electronic", scrap = "scrap_metal", junk = "junk";
            GameItem Body(bool reactor, int current, int max)
            {
                var item = Stock.Add(reactor ? ReactorHelper.REACTOR_ID : "module_extractor", uniqueId: 14);
                item.machine = reactor;
                item.tags[reactor ? ReactorHelper.REACTOR_TAG : UseCountHelper.USE_COUNT_ITEM_TAG] = 1;
                item.tags[reactor ? hp : uses] = current;
                item.tags[reactor ? cap : maxUses] = max;
                Buy(item, 23);
                return item;
            }
            void Case(string type, int current, int maximum, int after, int limit, int protection = 0, int price = 7)
            {
                bool reactor = type != electronic;
                var book = Start();
                var item = Body(reactor, current, maximum);
                item.tags["protection"] = protection;
                var input = UpgradePart(type, price);
                string key = Economy.Key(item), source = Economy.Key(input);
                int count = book.Journal.Count;
                ImproveTarget(input, item, () => {
                    item.tags[reactor ? hp : uses] = after;
                    item.tags[reactor ? cap : maxUses] = limit;
                    if (!reactor) item.unitValue += 40;
                    input.Destroy();
                });
                Economy.Audit(book);
                book = Reload(book);
                var e = book.Journal.Last();
                Check(book.Journal.Count == count + 1 && e.Kind == Kind.Use && !e.Missing
                    && e.Id.StartsWith(reactor ? "repair.reactor#" : "repair.extractor#")
                    && book.Balance(A.Expense) == price && book.Balance(A.Raw) == 0 && book.Cash == 77 - price
                    && book.Lots.Count == 1 && book.Lots[key].Net == 23 && e.Lines.Count == (price > 0 ? 1 : 0)
                    && book.TraceCost(count, source) == price && book.TraceCost(count, key) == price,
                    $"repair {type} {current}/{maximum} to {after}/{limit} expenses {price} after replay");
            }
            Case(electronic, 5, 6, 5, 5);
            Case(electronic, 0, 6, 4, 5);
            Case(electronic, 0, 1, 0, 0, price: 0);
            Case(scrap, 0, 100, 60, 100);
            Case(scrap, 92, 100, 100, 100, price: 0);
            Case(junk, 1, 100, 31, 95);
            Case(junk, 99, 100, 95, 95);
            Case(junk, 0, 4, 0, 0);
            Case(junk, 12, 25, 22, 22, protection: 2);
            Case(junk, 98, 100, 100, 100, protection: 5);

            void Packed(string type, string bundle)
            {
                var book = Start();
                bool reactor = type != electronic;
                var item = Body(reactor, 0, reactor ? 100 : 6);
                var loose = UpgradePart(type, 13);
                var pack = Stock.Add(bundle);
                pack.tags[TypeHelper.MATERIAL] = pack.tags[MaterialCompactorHelper.COMPACTED_TAG] = 1;
                pack.tags[MaterialCompactorHelper.COMPACTED_COUNT_INT] = 2;
                Buy(pack, 18);
                string key = Economy.Key(pack);
                book.Nrv[Economy.Key(item)] = 23;
                book.Nrv[Economy.Key(loose)] = 13;
                book.Nrv[key] = 10;
                book.Close(1, book.Cash, true);
                for (int n = 1; n <= 2; n++)
                {
                    int count = book.Journal.Count;
                    ImproveTarget(pack, item, () => {
                        var proxy = new GameItemElement { identifier = type, unitCount = 1, ownedWhenDetached = true };
                        proxy.tags[TypeHelper.MATERIAL] = 1;
                        ImproveTarget(proxy, item, () => {
                            if (reactor)
                            {
                                item.tags[cap] = type == scrap ? 100 : 100 - n * 5;
                                item.tags[hp] = type == scrap ? Math.Min(100, n * 60) : n * 30;
                            }
                            else { item.tags[maxUses] = 6 - n; item.tags[uses] = 4; }
                            proxy.Destroy();
                        });
                        if (n == 1) pack.tags[MaterialCompactorHelper.COMPACTED_COUNT_INT]--;
                        else pack.Destroy();
                    });
                    Economy.Audit(book);
                    Check(book.Journal.Count == count + 1 && book.Journal.Last().Estimated
                        && book.Balance(A.Expense) == 5 * n && book.Lots[Economy.Key(loose)].Net == 13
                        && (n == 1 ? book.Lots[key].Qty == 1 && book.Lots[key].Reserve == 4 : !book.Lots.ContainsKey(key)),
                        $"repair uses one net unit of {bundle}, pass {n}, no loose proxy");
                    book = Reload(book);
                }
            }
            Packed(electronic, "common_electronic_tray");
            Packed(junk, "compacted_junk");
            Packed(scrap, "compacted_scrap_metal");

            void Reject(string why, Action<GameItem,GameItem> edit, bool review = true,
                Action<GameItem,GameItem> prepare = null)
            {
                var book = Start();
                var item = Body(false, 5, 6);
                var input = UpgradePart(electronic);
                prepare?.Invoke(item, input);
                int count = book.Journal.Count;
                ImproveTarget(input, item, () => edit(item, input));
                Check(book.Journal.Count == count + (review ? 1 : 0) && (!review || book.Journal.Last().Id.StartsWith("repair.check#"))
                    && book.Balance(A.Expense) == 0 && book.Balance(A.Raw) == 7 && book.Cash == 70, why);
            }
            void Complete(GameItem t, GameItem i) { t.tags[maxUses] = 5; i.Destroy(); }
            Reject("repair cancelled", (t,i) => { }, false);
            Reject("repair no consumption", (t,i) => t.tags[maxUses] = 5, false);
            Reject("repair without max drop", (t,i) => i.Destroy());
            Reject("repair invalid current count", (t,i) => { Complete(t,i); t.tags[uses] = 4; });
            Reject("repair on full tool", Complete, prepare: (t,i) => t.tags[uses] = 6);
            Reject("repair rejects missing tag", Complete, prepare: (t,i) => t.tags.Remove(maxUses));
            Reject("modified maximum remains under review", (t,i) => { t.tags[maxUses] = 6; t.tags[uses] = 6; i.Destroy(); },
                prepare: (t,i) => t.tags[maxUses] = 7);
            Reject("advanced extractor has no basic repair", (t,i) => { }, false, (t,i) => t.identifier = "module_extractor_advanced");
            Reject("foreign material cannot be issued", Complete, false, (t,i) => i.MoveTo(Stock.Add("foreign").children));
            Reject("foreign body cannot be serviced", Complete, prepare: (t,i) => t.MoveTo(Stock.Add("foreign").children));
            Reject("body identity changed during repair", (t,i) => { Complete(t,i); t.uniqueId++; });
            Reject("repair failed to destroy original material", (t,i) => { t.tags[maxUses] = 5; i.MoveTo(null); });
            Reject("repair interrupted by reload", (t,i) => { Reload(Main.Current); Complete(t,i); }, false);
            Check(Main.Current.Balance(A.Expense) == 0, "reloaded book ignores previous repair");
            var b = Start();
            var tool = Body(false, 5, 6);
            var part = UpgradePart(electronic);
            ImproveTarget(part, tool, () => ImproveTarget(part, tool, () => Complete(tool, part)));
            Check(b.Balance(A.Expense) == 7 && b.Journal.Count(e => e.Kind == Kind.Use) == 1
                && b.Journal.Last().Kind == Kind.Issue, "reentrant repair costs one part and flags overlapping callbacks");
            b = Start();
            var device = Body(true, 0, 100);
            part = UpgradePart(scrap);
            ImproveTarget(part, device, () => {
                device.tags[hp] = 60; device.tags[ReactorUpgradeGraph.POINTS_INT] = 1; part.Destroy();
            });
            Check(b.Balance(A.Expense) == 0 && b.Balance(A.Equipment) == 23 && b.Journal.Last().Kind == Kind.Issue,
                "simultaneous upgrade point and repair stays under review");
        }
    }
}
