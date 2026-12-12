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
        }
    }
}
