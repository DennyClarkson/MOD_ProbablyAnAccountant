using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;

namespace ProbablyAccountant
{
    static class LiquidBasisTests
    {
        static void Check(bool ok, string scenario)
        {
            if (!ok) throw new Exception("Liquid basis: " + scenario);
        }

        static readonly Part Jug = new Part("item/21/jug", "jug", 1, 50);
        static readonly Part Bottle = new Part("item/22/wine_bottle", "wine_bottle", 1, 10);
        static Book Stock()
        {
            var b = new Book("liquid", 1);
            b.Opening(A.Cash, 100);
            b.Buy("jug", 25, Jug);
            b.Buy("bottle", 12, Bottle);
            return b;
        }

        static Book Reload(Book b) => Storage.Decode(Storage.Encode(b, null, null), b.Run, null);

        static void ZeroAndReuse()
        {
            var b = Stock();
            var spare = new Part("item/400/wine_bottle", "wine_bottle", 1, 12);
            b.Gift("free", spare);
            Check(b.Pour(Jug, spare, true, 3, 8, 40, null) && b.Lots[spare.Key].Estimated,
                "the gift now contains water with estimated cost");
            b = Reload(b);
            Check(b.Pour(spare, Jug, false, 3, 3, 0, null) && b.Journal.Last().Estimated &&
                b.Lots[Jug.Key].Estimated && !b.Lots[spare.Key].HasEstimatedCost &&
                b.Lots[spare.Key].Cost==0, "pouring out the last drop restores the proven free shell only");
            Check(b.Pour(Jug, Bottle, true, 2, 8, 40, null) && b.Lots[Bottle.Key].Estimated
                && b.SellWater(Bottle.Key, 0, 0, 1, 2) && b.Lots[Bottle.Key].Estimated
                && b.SellWater(Bottle.Key, 0, 0, 1, 1) && b.Journal.Last().Estimated
                && !b.Lots[Bottle.Key].Estimated && b.Lots[Bottle.Key].Cost==12,
                "only the full draw restores a proven standalone paid shell");
            Check(b.Pour(Jug,null,false,6,6,0,null) && b.Lots[Jug.Key].Estimated,
                "an estimated BASE shell stays estimated after emptying");
            b=Stock();
            b.Import(spare,0,true);
            Check(b.Pour(Jug,spare,true,1,2,40,null) && b.Pour(spare,null,false,1,1,0,null)
                && b.Lots[spare.Key].Estimated, "an estimated opening zero is not a gift");
            b=Stock();
            Check(b.Tap(Bottle, true) && b.TraceCost(3, Bottle.Key) == 0
                && b.BottleAt(Bottle.Key, 3) == BottleStage.Filled, "tap establishes free contents");
            Check(b.SellWater(Bottle.Key, 0, 0, 1, 2) && b.TraceCost(4, Bottle.Key) == 0
                && b.Pour(Bottle, null, false, 1, 1, 0, null) && b.TraceCost(5, Bottle.Key) == 0
                && b.Lots[Bottle.Key].Cost == 12 && !b.Lots[Bottle.Key].Estimated
                && b.BottleAt(Bottle.Key, 5) == BottleStage.Empty, "zero-cost sale and drain keep the shell");
            b.Sell("sale", 10, Bottle);
            b.Buy("reacquired", 40, Bottle);
            Check(!b.Pour(Bottle, null, false, 1, 1, 0, null)
                && b.Pour(Bottle, null, false, 1, 1, 8, null) && b.Lots[Bottle.Key].Cost == 8,
                "same-key acquisition needs a fresh basis");

            b = Stock();
            var gift = new Part("item/23/berry", "berry");
            b.Gift("gift", gift);
            Check(b.Tap(Bottle, true) && b.BottleInputs(b.Id("wine.start"), Bottle, new[] { gift }, true)
                && b.ReleaseBottle(b.Id("wine.discard"), Bottle, true)
                && b.Lots[Bottle.Key].Net == 12 && b.Balance(A.Loss) == 0
                && b.TraceCost(b.Journal.Count - 1, Bottle.Key) == 0,
                "a paid shell returning from zero-cost fermentation is not a disposal cost");

            b = Stock();
            Check(b.Tap(Jug, false, 40) && b.SellWater(Jug.Key, 75, 85, 1, 4)
                && b.Balance(A.Cost) == 5, "first refill uses value before dilution");
            b = Reload(b);
            var basis = b.ShellBasis(Jug.Key, 0, 0, out bool estimated);
            Check(!estimated && basis?.Cost == 5, "persisted shell needs no new estimate");
            b.GrowInput("farm", 1, null, Jug.Key, basis, 1, 3, false);
            Check(b.Balance(A.Wip) == 5 && b.Pour(Jug, Bottle, false, 2, 2, 0, null, 5)
                && b.Lots[Jug.Key].Cost == 5 && b.Lots[Bottle.Key].Cost == 22,
                "hydroponic use and transfer share the same remaining water");
            b = Reload(b);
            Check(b.Pour(Bottle, null, false, 1, 1, 0, null)
                && b.Lots[Bottle.Key].Cost == 6 && b.Balance(A.Loss) == 16,
                "mixed recipient also uses its own pre-transfer split");

            b = Stock();
            b.Nrv[Jug.Key] = 20;
            b.Nrv[Bottle.Key] = 9;
            b.Close(1, 63, true);
            Check(b.Pour(Jug, Bottle, true, 1, 1, 40, null)
                && b.BottleInputs(b.Id("wine.start"), Bottle, Array.Empty<Part>(), true),
                "impaired bottle and water enter WIP together");
            b = Reload(b);
            Check(b.ReleaseBottle(b.Id("wine.discard"), Bottle, true)
                && b.Lots[Bottle.Key].Net == 9 && b.Balance(A.Loss) == 24
                && b.Balance(A.Wip) == 0, "discard retains the shell's net WIP basis after reload");
        }

        static void LegacyImpairment()
        {
            var b = Stock();
            b.Nrv[Jug.Key] = 25;
            b.Nrv[Bottle.Key] = 9;
            b.Close(1, b.Cash, true);
            var water = new Part("item/23/water_ration", "water_ration", 1, 4);
            b.Buy("ration", 4, water);
            // A pre-split save records the ration voucher but no shell trailer.
            b.BottleInputs(b.Id("wine.water"), Bottle, new[] { water }, false);
            string checkpoint = Storage.Encode(b, null, null);
            Book Load() => Storage.Decode(checkpoint, "liquid", null);
            b = Load();
            Check(b.Pour(Bottle, null, false, 1, 1, 0, null) && b.Lots[Bottle.Key].Net == 9
                && b.Balance(A.Loss) == 7, "a pre-fill write-down belongs entirely to the old shell");
            b = Load();
            b.BottleInputs(b.Id("wine.start"), Bottle, Array.Empty<Part>(), true);
            string fermenting = Storage.Encode(b, null, null);
            b = Reload(b);
            Check(b.ReleaseBottle(b.Id("wine.discard"), Bottle, true) && b.Lots[Bottle.Key].Net == 9
                && b.Balance(A.Loss) == 7, "starting after migration preserves the impaired shell");
            b = Storage.Decode(fermenting, "liquid", null);
            b.Lots[Bottle.Key].Shell = null;
            b = Reload(b);
            Check(b.ReleaseBottle(b.Id("wine.discard"), Bottle, true) && b.Lots[Bottle.Key].Net == 9
                && b.Balance(A.Loss) == 7, "legacy WIP still proves the post-write-down ration cost");
            b = Load();
            b.Nrv[Jug.Key] = 25;
            b.Nrv[Bottle.Key] = 12;
            b.Close(2, b.Cash, true);
            b.Buy("topup", 4, water);
            b.BottleInputs(b.Id("wine.water"), Bottle, new[] { water }, false);
            b = Reload(b);
            Check(b.Pour(Bottle, null, false, 1, 1, 0, null) && b.Lots[Bottle.Key].Net == 9
                && b.Balance(A.Loss) == 11, "a later refill cannot dilute an existing allowance");
        }

        static void Rounding()
        {
            var b = new Book("cents", 1);
            b.Buy("jug", .07m, Jug);
            b.Buy("bottle", .11m, Bottle);
            b.Nrv[Jug.Key] = .03m;
            b.Nrv[Bottle.Key] = .10m;
            b.Close(1, b.Cash, true);
            for (int left = 7; left > 0; left--)
            {
                Check(b.Pour(Jug, Bottle, left == 7, 1, left, left == 7 ? 40 : 0, null),
                    "repeat small pours after a single BASE split");
                b = Reload(b);
                Check(b.Lots.Values.Sum(l => l.Cost) == .18m && b.Lots.Values.Sum(l => l.Reserve) == .05m
                    && b.Lots.Values.All(l => l.Shell.Value.Fits(l)), "cent rounding conserves both balances");
            }
            Check(b.Lots[Jug.Key].Cost == .01m && b.Lots[Jug.Key].Reserve == 0
                && b.Pour(Bottle, null, false, 7, 7, 0, null) && b.Lots[Bottle.Key].Cost == .11m
                && b.Lots[Bottle.Key].Reserve == .01m && b.Balance(A.Loss) == .07m,
                "the last draw leaves both original shell allocations");
        }

        static void StorageChecks()
        {
            var b = Stock();
            Check(b.Tap(Bottle, true), "tap before legacy save");
            b.Lots[Bottle.Key].Shell = null; // Before the optional trailer.
            string Save() => Storage.Encode(b, null, null);
            string old = Save();
            b = Storage.Decode(old, b.Run, null);
            Check(Save() == old && !b.Lots[Bottle.Key].Shell.HasValue
                && b.Pour(Jug, Bottle, false, 1, 2, 40, null), "read legacy root and reuse proven empty state");
            string token = Save();
            b = Storage.Decode(token, b.Run, null);
            Check(token.Length <= 3072 && Save() == token && b.Lots[Jug.Key].Shell?.Cost == 5
                && b.Lots[Bottle.Key].Shell?.Cost == 12, "inline root with sorted independent shells");

            // Recompute the outer checksum so each rejection exercises the
            // trailer parser independently of the hash check.
            byte[] original;
            using (var stream = new MemoryStream(Convert.FromBase64String(token.Split('.')[2])))
            using (var gzip = new GZipStream(stream, CompressionMode.Decompress))
            using (var plain = new MemoryStream())
            {
                gzip.CopyTo(plain);
                original = plain.ToArray();
            }
            int trailer = original.Length - 8 - 2 * 36;
            void Reject(int offset, int value, int cut = 0)
            {
                var raw = original.Take(original.Length - cut).ToArray();
                BitConverter.GetBytes(value).CopyTo(raw, trailer + offset);
                using var stream = new MemoryStream();
                using (var gzip = new GZipStream(stream, CompressionMode.Compress, true))
                    gzip.Write(raw, 0, raw.Length);
                var block = stream.ToArray();
                using var sha = SHA256.Create();
                string hash = BitConverter.ToString(sha.ComputeHash(block)).Replace("-", "").ToLowerInvariant();
                string damaged = "pa1i." + hash + "." + Convert.ToBase64String(block);
                try { Storage.Decode(damaged, b.Run, null); }
                catch (InvalidDataException) { return; }
                throw new Exception("Accepted damaged liquid trailer at " + offset);
            }
            Reject(0, 0);       // Unknown magic/version.
            Reject(4, 3);       // Count larger than inventory.
            Reject(4, 2, 1);    // Truncated final decimal.
            Reject(8, -1);      // Negative index.
            Reject(44, 0);      // Duplicate index.
            Reject(44, 2);      // Past last lot.
            Reject(12, 10000);  // Shell exceeds total.
            Reject(28, 10000);  // Shell allowance exceeds lot allowance.

            var files = new Dictionary<string,byte[]>();
            byte[] Read(string path) => files.TryGetValue(path, out var value) ? value : null;
            for (int i = 0; i < 600; i++)
            {
                var spare = new Part("item/" + (500 + i) + "/jug", "jug", 1, 5);
                b.Buy("spare/" + i, i + .25m, spare);
                Check(b.Tap(spare, true), "bulk split");
            }
            string external = Storage.Encode(b, files.Add, Read);
            var copy = Storage.Decode(external, b.Run, Read);
            Check(external.StartsWith("pa1e.", StringComparison.Ordinal) && external.Length <= 3072
                && external == Storage.Encode(copy, files.Add, Read) && copy.Lots.Count == 602
                && copy.Lots["item/1099/jug"].Shell?.Cost == 599.25m
                && copy.Lots[Jug.Key].Shell?.Cost == 5, "external root, unchanged chunk hashes and stable reload");
        }

        public static void Run()
        {
            ZeroAndReuse();
            LegacyImpairment();
            Rounding();
            StorageChecks();
            var b = Stock();
            Check(b.Pour(Jug, Bottle, true, 50, 100, 40, null), "initial BASE split");
            string token = Storage.Encode(b, null, null);
            Book Load() => Storage.Decode(token, "liquid", null);
            b = Load();
            Check(b.Tap(Jug, false) && b.Pour(Jug, Bottle, false, 50, 100, 40, null)
                && b.Lots[Jug.Key].Cost == 10 && b.Lots[Bottle.Key].Cost == 27,
                "free refill dilutes the original 10 and protects the shell");
            Check(b.Pour(Jug, null, false, 50, 50, 0, null) && b.Lots[Jug.Key].Cost == 5
                && b.Balance(A.Loss) == 5, "known remaining contents need no new BASE");
            Check(b.Pour(Bottle, null, false, 100, 100, 0, null) && b.Lots[Bottle.Key].Cost == 12
                && b.Balance(A.Loss) == 20, "recipient keeps its own shell");
            b.Close(1, 63);
            Check(new Report(b, 1, 1).Verified, "stock and cash still reconcile");
            b = Load();
            Check(b.Pour(Jug, null, false, 50, 50, 0, null) && b.Balance(A.Loss) == 10
                && b.Lots[Bottle.Key].Cost == 22, "fork restores first partial pour");
            b.ResumeAfterGap(4);
            b.Buy("new jug", 50, Jug);
            Check(b.Pour(Jug, null, false, 100, 100, 40, null) && b.Lots[Jug.Key].Cost == 10,
                "key reuse after a gap cannot revive the old shell");

            b = Stock();
            b.Nrv[Jug.Key] = 20;
            b.Nrv[Bottle.Key] = 12;
            b.Close(1, 63, true);
            Check(b.Pour(Jug, Bottle, true, 100, 100, 40, null) && b.Journal.Last().InternalCost == 16,
                "memo reports transferred net");
            b = Storage.Decode(Storage.Encode(b, null, null), b.Run, null);
            Check(b.Pour(Bottle, null, false, 100, 100, 0, null)
                && b.Lots[Bottle.Key].Cost == 12 && b.Lots[Bottle.Key].Reserve == 0
                && b.Lots[Jug.Key].Cost == 5 && b.Lots[Jug.Key].Reserve == 1 && b.Balance(A.Loss) == 21,
                "transferred write-down stays with water until drain");
            b.Nrv[Jug.Key] = b.Nrv[Bottle.Key] = 100;
            b.Close(2, 63, true);
            Check(b.Balance(A.Loss) == 20 && b.Balance(A.Goods) == 17 && new Report(b, 1, 2).Verified,
                "reversal cannot recover the drained allowance");
            Console.WriteLine("Liquid basis: dilution, rounding, impairment, branches and root validation passed.");
        }
    }
}
