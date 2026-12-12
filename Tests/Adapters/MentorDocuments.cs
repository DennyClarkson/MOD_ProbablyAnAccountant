using System;
using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static void ClearCounter(Action change, bool night = true)
        {
            if (night) CraftHook("ConverterNight", "Prefix");
            try
            {
                object[] args = { EmporiumEntry.Instance, null };
                CraftHook("FrontClear", "Prefix", args);
                change();
                CraftHook("FrontClear", "Postfix", args[1]);
                CraftHook("FrontClear", "Postfix", args[1]);
            }
            finally { if (night) CraftHook("ConverterNight", "Finalizer"); }
        }

        static void MentorDocuments()
        {
            const string callback = "<MentorShotgunDialog>b__42_1", guide = "aug_id_guide";
            GameItem Document(string id, int value, int number) =>
                Tagged(Tagged(EmporiumEntry.Instance.frontInvinvElement.Add(id, value: value, uniqueId: number),
                    TypeHelper.DOCUMENT), GeneralHelper.IMPORTANT_TAG);
            var b = GiftDay(12);
            Store.skipIntro = true;
            GameItem page = null, book = null;
            Settle(callback, () => {
                page = Document("tutorial_page", 0, 1);
                book = Document(guide, 50, 2);
            }, repeatNotification: true);
            Settle(callback, () => { });
            Check(Economy.Stock().Single() == book && b.Journal.Count == 2 &&
                b.Journal.Last().Id.StartsWith("story.mentor.grant#") && b.Journal.Last().Kind == Kind.Gift &&
                !b.Journal.Last().Lines.Any(), "day 12 mentor gives one valued guide and a zero-value memorandum");
            page.MoveTo(Stock);
            book.MoveTo(Stock);
            ClearCounter(() => { });
            Economy.Audit(b);
            b.Close(12, Store.playerCash);
            b = Reload(b);
            Check(b.Day == 13 && b.Cash == 100 && b.Lots.Count == 1 && KnownGift(b.Lots[Economy.Key(book)]) &&
                b.Balance(A.Suspense) == 0 && b.Journal.Count == 3,
                "back-counter guide survives overnight audit and reload at known zero cost");

            b = GiftDay(12);
            Settle(callback, () => {
                page = Document("tutorial_page", 0, 1);
                Document(guide, 50, 2).Destroy();
            });
            ClearCounter(page.Destroy);
            Economy.Audit(b);
            Check(b.Journal.Count == 1 && !b.Lots.Any(), "no mentor receipt for failed placement or page only");
            Settle(callback, () => book = Document(guide, 50, 3));
            ClearCounter(book.Destroy);
            Economy.Audit(b);
            Check(b.Journal.Count == 3 && b.Journal.Last().Id.StartsWith("front.clear#") &&
                b.Journal.Last().Kind == Kind.Use && !b.Journal.Last().Lines.Any() && !b.Lots.Any() &&
                !b.Journal.Any(e => e.Missing), "destroyed front-counter guide clears quantity without an unexplained loss");

            b = GiftDay(12);
            var front = EmporiumEntry.Instance.frontInvinvElement;
            var box = front.Add("case", uniqueId: 4);
            Buy(box, 10);
            var contents = box.children.Add("wood", 2);
            Buy(contents, 8);
            var back = Stock.Add("wood", 3);
            Buy(back, 12);
            var foreign = front.Add("foreign");
            var moved = front.Add("fruit");
            Buy(moved, 3);
            ClearCounter(() => { moved.MoveTo(Stock); box.Destroy(); foreign.Destroy(); });
            Economy.Audit(b);
            Check(b.Balance(A.Loss) == 18 && b.Cash == 67 && b.Balance(A.Suspense) == 0 &&
                b.Lots[Economy.Key(back)].Net == 12 && b.Lots[Economy.Key(moved)].Net == 3 &&
                b.Journal.Count == 7 && !b.Journal.Any(e => e.Missing),
                "front-counter clear excludes moved or foreign goods and preserves remaining pool cost");
            moved.MoveTo(front);
            ClearCounter(() => { b.Use("nested", Economy.Describe(moved), A.Loss); moved.Destroy(); });
            Check(b.Journal.Count == 8 && b.Balance(A.Loss) == 21, "front-counter nested loss is not duplicated");
            back.MoveTo(front);
            ClearCounter(back.Destroy, false);
            Check(b.Journal.Count == 8 && b.Lots[Economy.Key(back)].Net == 12,
                "leaving the store outside EndNight does not record a front-counter loss");

            b = GiftDay(12);
            var bundle = EmporiumEntry.Instance.frontInvinvElement.Add("wood", 2);
            Buy(bundle, 8);
            ClearCounter(() => {
                b.Use("partial", new Part(Economy.Key(bundle), "wood"), A.Loss);
                bundle.Destroy();
            });
            Check(b.Journal.Last().Id.StartsWith("front.clear.mismatch#") && b.Balance(A.Loss) == 4,
                "front-counter partial nested posting is flagged without a second charge");
            b = GiftDay(12);
            book = Document(guide, 50, 1);
            Buy(book, 11);
            ClearCounter(() => { book.Destroy(); GiftDay(12); });
            Check(b.Journal.Count == 2 && Main.Current.Journal.Count == 1,
                "front-counter callbacks cannot post across ledgers");
            b = GiftDay(12);
            book = Document(guide, 50, 1);
            Buy(book, 11);
            ClearCounter(() => { book.Destroy(); Store.playerCash--; });
            Check(b.Journal.Last().Id.StartsWith("front.clear.mismatch#") && b.Balance(A.Loss) == 0,
                "front-counter unexpected cash stays under review");

            b = GiftDay(12);
            book = Document(guide, 50, 1);
            book.MoveTo(Stock);
            Economy.Audit(b);
            Check(b.Journal.Last().Kind == Kind.Base && b.Balance(A.Suspense) == -50 &&
                b.Lots[Economy.Key(book)].Estimated, "unobserved retained guide needs review, not an assumed gift");

            b = GiftDay(14);
            page = Document("tutorial_page", 0, 743);
            var paper = Document("newspaper", 0, 895);
            book = Document(guide, 50, 744);
            Buy(book, 0);
            Sale(book, 42);
            Sale(page, 0); Sale(page, 0);
            Sale(paper, 0); Sale(paper, 0);
            var deliveries = b.Journal.Where(e => e.Id.StartsWith("paper.delivery#")).ToList();
            Check(deliveries.Count == 2 && deliveries.All(e => !e.Missing && !e.Estimated &&
                e.Kind == Kind.Sell && !e.Lines.Any()) && Book.Mentions(deliveries[0], Economy.Key(page)) &&
                Book.Mentions(deliveries[1], Economy.Key(paper)), "mixed checkout records free papers once as notes");
            Check(b.Cash == 142 && b.Balance(A.Cost) == 0 && b.Balance(A.Sales) == -42 &&
                !b.Lots.Any() && !b.Journal.Any(e => e.Missing), "papers have no money, cost or inventory effect");
            b = Reload(b);
            Sale(paper, 0);
            Check(b.Journal.Count == 5, "free document replay after reload");

            b = GiftDay(14);
            page = Document("tutorial_page", 0, 1);
            Buy(page, 8);
            Sale(page, 0);
            Check(!b.Lots.Any() && b.Balance(A.Cost) == 8 && !b.Journal.Last().Missing,
                "booked document retains cost even if current BASE and proceeds are zero");
            Sale(Document(guide, 50, 2), 0);
            Check(b.Journal.Last().Missing, "unbooked valuable guide stays under review");
            Sale(Tagged(Document("newspaper", 0, 3), "BOUGHT_PRICE_TAG"), 0);
            Check(b.Journal.Last().Missing, "bought-price marker excludes paper shortcut");
            Sale(Document("newspaper", 0, 4), 10);
            Check(b.Journal.Last().Missing && b.Balance(A.Sales) == -10, "paid sale cannot use memo shortcut");
            var packed = Document("notes_case", 0, 5);
            var insert = packed.children.Add("insert", value: 12, uniqueId: 6);
            Buy(insert, 12);
            Sale(packed, 0);
            Check(b.Journal.Last().Missing && b.Balance(A.Cost) == 20 && !b.Lots.Any(),
                "document bundle keeps normal cost flow for its contents");

            b = GiftDay(14);
            GameItem Slip(string id, int n, params string[] tags)
            {
                var slip = Tagged(Stock.Add(id, value: 0, uniqueId: n), TypeHelper.DOCUMENT);
                foreach (var tag in tags) Tagged(slip, tag);
                return slip;
            }
            var intel = Slip("slip", 990, "SLIP_TITLE", "SLIP_BODY", "SLIP_DATA");
            var inspection = Slip("sec_slip", 991, "title", "body");
            var order = Slip("procurement_slip", 992, "PROCUREMENT_HEADER", "PROCUREMENT_ORDER_BODY", "PROCUREMENT_DAY");
            b.Post(b.Id("information"), A.Expense, A.Cash, 50, Flow.Operating);
            Store.playerCash -= 50;
            Economy.Audit(b);
            Check(!Economy.Stock().Any() && b.Journal.Count == 2 && !b.Lots.Any(),
                "service receipts and order notices do not create unexplained stock at close");
            Sale(intel, 0);
            Sale(intel, 0);
            Check(b.Journal.Count == 3 && b.Journal.Last().Id.StartsWith("information.paper#") &&
                b.Balance(A.Expense) == 50 && b.Cash == 50 && !b.Journal.Last().Missing,
                "zero-price intel slip does not expense the market information twice");
            Sale(inspection, 0);
            Sale(order, 0);
            Check(b.Journal.Count == 5 && b.Journal.Skip(3).All(e => e.Id.StartsWith("paper.delivery#") &&
                !e.Lines.Any() && !e.Missing), "inspection and order papers have no release cost");
            var bare = Slip("slip", 993, "SLIP_TITLE", "SLIP_BODY");
            var foreignSlip = Slip("mod_receipt", 994, "SLIP_TITLE", "SLIP_BODY", "SLIP_DATA");
            var priced = Slip("slip", 995, "SLIP_TITLE", "SLIP_BODY", "SLIP_DATA", "BOUGHT_PRICE_TAG");
            var valuable = Slip("sec_slip", 996, "title", "body");
            valuable.unitValue = 18;
            Check(Economy.Stock().Count == 4, "untagged, modded, bought or valuable notes remain in inventory");
            foreach (var item in new[] { bare, foreignSlip, priced, valuable }) Sale(item, 0);
            Check(b.Journal.Skip(5).Count(e => e.Missing) == 4,
                "no blanket exemption for zero-price vouchers");
            b = GiftDay(28);
            var repo=Slip("slip", 997, "SLIP_TITLE", "SLIP_BODY");
            repo.slipTitle="Repo Slip";
            Economy.Audit(b);
            Check(!Economy.Stock().Any() && b.Journal.Count==1 && !b.Lots.Any(),
                "repossession receipt has no value and is not a fresh stock receipt");
            Sale(repo,0);
            Check(b.Journal.Count==2 && b.Journal.Last().Id.StartsWith("paper.delivery#") &&
                !b.Journal.Last().Missing && b.Cash==100, "repossession receipt handover is a memo only");
            var similar=Slip("slip", 998, "SLIP_TITLE", "SLIP_BODY");
            similar.slipTitle="Repo Slip II";
            var bought=Slip("slip", 999, "SLIP_TITLE", "SLIP_BODY", "BOUGHT_PRICE_TAG");
            bought.slipTitle="Repo Slip";
            var noBody=Slip("slip", 1000, "SLIP_TITLE");
            noBody.slipTitle="Repo Slip";
            Check(Economy.Stock().Count==3, "no receipt shortcut for similar titles, paid or incomplete papers");
        }
    }
}
