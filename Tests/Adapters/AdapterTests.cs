using System;
using System.Reflection;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static int checks;
        static PlayerStore Store => PlayerStore.Instance;
        static StoreClient Client => Store.currentClientInstance;
        static GameInventory Stock => EmporiumEntry.Instance.stock;
        static Book Start()
        {
            PlayerStore.Instance = new PlayerStore { playerCash = 100 };
            EmporiumEntry.Instance = new EmporiumEntry();
            var book = Main.Current = new Book("test", 1);
            book.Opening(A.Cash, Store.playerCash);
            return book;
        }

        static Book Reload(Book b) => Main.Current = Storage.Decode(Storage.Encode(b, null, null), b.Run, null);

        static void Buy(GameItem item, int price)
        {
            Store.playerCash -= price;
            Main.Current.Buy(Main.Current.Id("setup"), price, Economy.Describe(item));
        }

        static void Check(bool pass, string scenario)
        {
            if (!pass) throw new Exception("FAIL " + scenario);
            Console.WriteLine("PASS " + scenario);
            checks++;
        }

        // Invoke the observers directly. Reflection passes out __state back through args.
        static object Call(Type adapter, string patch, string method, params object[] args)
        {
            var type = patch == null ? adapter : adapter.GetNestedType(patch, BindingFlags.NonPublic);
            var hook = type?.GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic);
            if (hook == null) throw new MissingMethodException(adapter.Name + "." + patch, method);
            return hook.Invoke(null, args);
        }

        internal static void Run()
        {
            Console.WriteLine("OFFLINE synthetic callbacks only. Game signatures, patch installation and timing untested.");
            Inventory();
            DisposalReplay();
            StockUpgrades();
            WholesaleAndValues();
            Trades();
            CommissaryReplay();
            StoryActions();
            LoanReplay();
            int story = checks;
            Production();
            MaterialReplay();
            ConversionReplay();
            ManualDismantlingReplay();
            AfterHoursReplay();
            CraftingReplay();
            BottlePrintingReplay();
            StackReceiptReplay();
            FermentationReplay();
            ImprovementReplay();
            RepairsReplay();
            LiquidReplay();
            WaterProcessingReplay();
            int production = checks - story;
            VendingAndLease();
            ServiceQuotes();
            int vending = checks - story - production;
            ConsumptionReplay();
            Console.WriteLine($"PASS offline adapters, {story} inventory/story/trade + {production} production + {vending} vending/lease + {checks-story-production-vending} consumption/stash = {checks} checks.");
        }
    }

    static class Runner
    {
        static void Main() => AdapterTests.Run();
    }
}
