using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace ProbablyAccountant
{
    internal static class StorageTests
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("Storage: " + message);
        }

        static void Reject(Action action, string message)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new Exception("Storage accepted " + message);
        }

        static Entry Sale(int i, decimal price = 3.05m) => new Entry {
            Day = 6, Id = "trade/" + i, Item = "零件#" + i, Kind = Kind.Sell, Estimated = true,
            Lines = {
                new Line { Debit = A.Cash, Credit = A.Sales, Amount = price, Flow = Flow.Operating, Item = "货物" },
                new Line { Debit = A.Cost, Credit = A.Goods, Amount = 1.5m, Item = null }
            }
        };

        public static void Run()
        {
            var files = new Dictionary<string,byte[]>();
            void Write(string path, byte[] bytes) => files.Add(path, bytes);
            byte[] Read(string path) => files.TryGetValue(path, out var bytes) ? bytes : null;
            const string run = "test-局";
            Book Load(string token) => Storage.Decode(token, run, Read);
            string Save(Book book) => Storage.Encode(book, Write, Read);

            var b = new Book(run, 5) { Day = 6, AssetLife = 33, Impairment = true, Rate = .14m };
            b.Lots["A"] = new Lot { Type = "机床", Account = A.Equipment, Qty = 1.25m, Cost = 61.15m,
                Reserve = 9.20m, Estimated = true, Life = 14, Used = 3 };
            b.Lots["B"] = new Lot { Qty = 1, Missing = true, Account = A.Wip };
            b.Nrv["A"] = 5;
            b.MachineJob["station"] = "B";
            b.Journal.Add(new Entry { Day = 5, Id = "seal", Kind = Kind.Seal, Model = 3,
                Valuation = -9.12345m, Rate = .125m, Impairment = true, Missing = true });
            b.Journal.Add(Sale(0));
            b.RestoreIndex();
            string small = Save(b);
            Check(files.Count == 0 && small.Length <= 3072, "small save needs an external file");
            var copy = Load(small);
            var lot = copy.Lots["A"];
            var seal = copy.Journal[0];
            var sale = copy.Journal[1];
            Check(copy.First == 5 && copy.Day == 6 && copy.AssetLife == 33 && copy.Impairment &&
                copy.Rate == .14m && copy.Nrv.Count == 0 && copy.MachineJob.Count == 0, "book fields");
            Check(lot.Type == "机床" && lot.Account == A.Equipment && lot.Qty == 1.25m && lot.Net == 51.95m &&
                lot.Life == 14 && lot.Used == 3 && lot.Estimated && copy.Lots["B"].Missing, "lots");
            Check(seal.Id == "seal" && seal.Kind == Kind.Seal && seal.Missing && seal.Model == 3 &&
                seal.Impairment && seal.Valuation == -9.12345m && seal.Rate == .125m, "historical valuation");
            Check(sale.Estimated && sale.Item == "零件#0" && sale.Lines[0].Item == "货物" &&
                sale.Lines[1].Item == null && sale.Lines[0].Flow == Flow.Operating && sale.Valuation == null &&
                copy.Cash == 3.05m && copy.Balance(A.Goods) == -1.5m, "journal and indexes");
            Check(Save(copy) == small, "unstable round trip");
            Reject(() => Storage.Decode(small, "another-run", Read), "foreign run");
            Reject(() => Load(small.Remove(8, 1).Insert(8, "!")), "invalid inline hash");
            Reject(() => Load("pa2i." + small.Substring(5)), "unknown version");

            for (int i = 1; i < 600; i++) b.Journal.Add(Sale(i));
            b.RestoreIndex();
            string old = Save(b);
            int blocks = files.Count;
            Check(blocks == 3 && old.Length <= 3072 && Save(b) == old, "chunk count or deduplication");
            var original = files.First();
            var branch = Load(old);
            branch.Journal.Add(Sale(600, 19));
            string first = Save(branch);
            Check(files.Count == blocks + 1, "rewrote unchanged history");
            branch = Load(old);
            branch.Journal.Add(Sale(600, 42));
            string second = Save(branch);
            Check(second != first && Load(old).Cash == b.Cash && Load(first).Cash == b.Cash + 19 &&
                Load(second).Cash == b.Cash + 42 && Load(old).Journal.Count == 601, "branch rollback");

            files.Remove(original.Key);
            Reject(() => Load(old), "missing history");
            void MustKeep() => throw new Exception("Storage discarded a recoverable checkpoint");
            Reject(() => Storage.RestoreForDay(old, run, 5, Read, MustKeep), "missing future history");
            files[original.Key] = new byte[] { 1 };
            Reject(() => Load(old), "corrupt history");
            Reject(() => Storage.RestoreForDay(old, run, 5, Read, MustKeep), "corrupt future history");
            var invalid = Load(small);
            invalid.Journal.Last().Day++;
            string malformed = Save(invalid);
            try
            {
                Storage.RestoreForDay(malformed, run, 5, Read, MustKeep);
                throw new Exception("Storage accepted a journal beyond its checkpoint day");
            }
            catch (InvalidOperationException) { } // RestoreIndex rejects a future entry.
            Reject(() => Storage.RestoreForDay(small, run, 0, Read, MustKeep), "invalid game day");
            foreach (Action<Book> change in new Action<Book>[] {
                book => book.Lots["A"].Qty = -1,
                book => book.Lots["A"].Reserve = -1,
                book => book.Lots["A"].Reserve = book.Lots["A"].Cost + .01m
            })
            {
                var broken = Load(small);
                change(broken);
                Reject(() => Storage.RestoreForDay(Save(broken), run, 5, Read, MustKeep), "invalid stock lot");
            }
            foreach (Action<Book> change in new Action<Book>[] {
                book => book.Journal.Last().Day = 5, // voucher after the seal
                book => book.Journal.Last().Id = " ",
                book => book.Journal.Add(new Entry { Id = "second", Kind = Kind.Seal, Day = 6 }),
                book => book.Journal.Insert(1, new Entry { Id = "repeat", Kind = Kind.Seal, Day = 5 })
            })
            {
                var broken = Load(small);
                change(broken);
                try
                {
                    Storage.RestoreForDay(Save(broken), run, 5, Read, MustKeep);
                    throw new Exception("Storage accepted an invalid event or day boundary");
                }
                catch (InvalidOperationException) { }
            }
            int repaired=0;
            string healed=Storage.Encode(b,(key,bytes)=>{ repaired++; files[key]=bytes; },Read);
            Check(repaired==1 && healed==old && Load(old).Cash==b.Cash,"repair of interrupted write");
            Reject(() => Storage.Encode(b, (_, bytes) => { }, _ => null), "silent write failure");
            var boundary = Load(old);
            boundary.Journal.RemoveRange(512, boundary.Journal.Count - 512);
            boundary.RestoreIndex();
            string exact = Save(boundary);
            Check(files.Count == blocks + 2 && Load(exact).Journal.Count == 512,
                "exact boundary duplicated existing chunks");
            boundary.Journal.Add(Sale(800));
            Check(Load(Save(boundary)).Journal.Count == 513 && Load(exact).Journal.Count == 512,
                "one-entry final chunk");

            for (int i = 0; i < 500; i++) b.Lots["K/" + i] = new Lot {
                Type = "批次" + i, Qty = 1, Account = A.Goods, Cost = i * 3.95m };
            int before = files.Count;
            string large = Save(b);
            Check(large.Length <= 3072 && files.Count == before + 1 && Save(Load(large)) == large &&
                Load(large).Lots.Count == 502, "large current state");
            Reject(() => Storage.Decode(large, "other", Read), "foreign external checkpoint");
            Reject(() => Storage.Decode(large, run, _ => null), "missing external checkpoint");
            Reject(() => Storage.Decode(large.Substring(0, 5) + "../" + new string('0', 61), run,
                _ => throw new Exception("untrusted path reached read")), "invalid address");
            Rollback(large, run, Read);
            SealedChunks();
            Console.WriteLine($"Storage: inline {small.Length}, chunked {old.Length}, external {large.Length} chars");
            if (Environment.GetEnvironmentVariable("PA_STORAGE_BENCHMARK") == "1")
            {
                OversizeProbe();
                Measure(7);
                Measure(1000);
            }
        }

        static void OversizeProbe()
        {
            var files = new Dictionary<string, byte[]>();
            byte[] Read(string key) => files.TryGetValue(key, out var data) ? data : null;
            var b = new Book("large-vouchers", 1);
            string detail = new string('货', 10923);
            for (int i = 0; i < 1025; i++)
            {
                b.Issue(b.Id("wide"), detail);
                if (i < 1023) continue;
                string token = Storage.Encode(b, (path, data) => files[path] = data, Read);
                var copy = Storage.Decode(token, b.Run, Read);
                Check(copy.Journal.Count == i + 1 && copy.Journal.All(e => e.Item == detail),
                    "whole book exceeds 32 MiB but its individual blocks fit");
            }
            Console.WriteLine("Storage: the 1024/1025 journal split boundary passed");
        }

        static void SealedChunks()
        {
            var files = new Dictionary<string,byte[]>();
            byte[] Read(string key) => files.TryGetValue(key, out var bytes) ? bytes : null;
            void Write(string key, byte[] bytes) => files[key] = bytes;
            var b = new Book("sealed-cache", 1);
            string Save() => Storage.Encode(b, Write, Read);
            Book Load(string token) => Storage.Decode(token, b.Run, Read);
            for (int i = 0; i < 1279; i++) b.Post(b.Id("loan"), A.Cash, A.Debt, 1, Flow.Financing);
            b.Close(1, b.Cash); // five complete chunks
            string original = Save();
            Check(Save() == original && Load(original).Cash == 1279, "repeat sealed chunks");
            var first = files.First();
            files[first.Key] = new byte[] { 1 };
            Reject(() => Storage.Encode(b, (_, __) => { }, Read), "cached corrupt chunk");
            Check(Save() == original && files[first.Key].SequenceEqual(first.Value), "repair cached chunk");
            files.Remove(first.Key);
            Check(Save() == original && files[first.Key].SequenceEqual(first.Value), "replace missing cached chunk");
            for (int i = 0; i < 256; i++) b.Post(b.Id("new"), A.Cash, A.Debt, 2, Flow.Financing);
            string tail = Save();
            b.Journal.Last().Item = "open change";
            Check(tail != Save() && Load(tail).Cash == 1791, "never cache open vouchers");
            b.Journal[0].Lines[0].Amount += 9;
            b.RestoreIndex();
            string branch = Save();
            Check(Load(branch).Cash == 1800 && Load(original).Cash == 1279, "same-length rebuild");
            b.Run = "another-run";
            Check(Load(Save()).Cash == 1800, "different run reused journal chunks");
        }

        static void Rollback(string future, string run, Func<string,byte[]> read)
        {
            string active = future;
            void Detach() => active = "";
            Book Restore(int day) => Storage.RestoreForDay(active, run, day, read, Detach);
            Check(Restore(6).Day == 6 && Restore(7).Day == 6 && active == future, "eligible root detached");
            Reject(() => Storage.RestoreForDay(active, run, 5, _ => null, Detach), "missing future root");
            Reject(() => Storage.RestoreForDay(active, "other", 5, read, Detach), "foreign future root");
            Check(active == future, "lost recovery pointer");

            string mark=Storage.RecoveryMark(future,5);
            Check(Storage.RecoveryDay(future,mark,6)==5 && Storage.RecoveryDay(future,mark,4)==4,
                "missing blocks must not increase the permitted day");
            Check(Storage.RecoveryDay(future,mark,8)==5 && Storage.RecoveryDay("other",mark,8)==8 &&
                Storage.RecoveryDay(future,"",7)==7,"recovery condition follows only the failed save token");
            Check(Storage.RecoveryDay(future,Storage.RecoveryMark(future,int.MaxValue),int.MaxValue)==int.MaxValue,
                "largest valid recovery day");
            // Pre-checksum marker for the literal token "legacy-fixture".
            const string legacy="2d5b93caf42d3260f7709ab401a84dd65742cf88d5d60e36f75075e02ab59df7.5";
            Check(Storage.RecoveryDay("legacy-fixture",legacy,7)==5 && Storage.RecoveryDay(future,legacy,7)==7,
                "legacy recovery marker compatibility");
            Check(mark.StartsWith("v2.",StringComparison.Ordinal),"v2 recovery marker");
            // Every single valid digit change must fail before the digest
            // comparison can classify a damaged marker as another branch's.
            for(int i=0;i<mark.Length;i++)
            {
                string damaged=mark.Substring(0,i)+(mark[i]=='6'?"7":"6")+mark.Substring(i+1);
                Reject(()=>Storage.RecoveryDay(future,damaged,7),"single-character marker damage at "+i);
                Reject(()=>Storage.RecoveryDay("other",damaged,7),"unrelated damaged marker at "+i);
            }
            foreach (string invalid in new[] {
                "broken", "!" + legacy.Substring(1), "A" + legacy.Substring(1),
                legacy.Substring(0,63) + "g.5", legacy.Substring(0,64) + "/5",
                mark.Substring(0,mark.Length-65), mark.Substring(3), mark+"0"
            })
                Reject(()=>Storage.RecoveryDay(future,invalid,7),"corrupt recovery hash or separator");
            foreach (string suffix in new[] { "", "0", "05", "-1", "+5", "5 ", "5\0", "2147483648" })
            foreach (string token in new[] { future, "other" })
                Reject(()=>Storage.RecoveryDay(token,legacy.Substring(0,65)+suffix,7),
                    "corrupt recovery day on matching or unrelated token");
            string retained=future;
            var recovered=Storage.RestoreForDay(retained,run,Storage.RecoveryDay(retained,mark,6),read,()=>retained="");
            Check(recovered==null && retained=="","restoring missing blocks at catch-up revived a future branch");
            var oldDay=Storage.RecoveryMark(future,6);
            Check(Storage.RestoreForDay(active,run,Storage.RecoveryDay(active,oldDay,8),read,Detach).Day==6 &&
                active==future,"recoverable prior history was discarded");
            var branch = Restore(5);
            Check(branch == null && active == "", "future root survived rollback");
            branch = new Book(run, 5);
            branch.Opening(A.Cash, 100);
            branch.Issue(branch.Id("checkpoint"));
            branch.Close(5, 100);
            for (int i = 0; i < 1100; i++) branch.Post("new/" + i, A.Cash, A.Sales, 1, Flow.Operating);
            Reject(() => active = Storage.Encode(branch, (_, __) => { }, _ => null), "failed branch write");
            Check(active == "", "write failure restored future root");
            var files = new Dictionary<string,byte[]>();
            byte[] Read(string key) => files.TryGetValue(key, out var bytes) ? bytes : read(key);
            active = Storage.Encode(branch, files.Add, Read);
            var reloaded = Storage.RestoreForDay(active, run, 6, Read, Detach);
            Check(reloaded.Cash == 1200 && reloaded.Lots.Count == 0 && new Report(reloaded, 5, 5).Missing &&
                reloaded.Journal.All(e => e.Id != "trade/0") && Storage.Decode(future, run, read).Lots.Count == 502,
                "future branch returned at catch-up or old backup was lost");
        }

        // Opt-in synthetic codec benchmark, including index reconstruction. All files
        // live in a dictionary and are copied on read/write. No game or disk access.
        static void Measure(int days)
        {
            var book = new Book("synthetic-run", 1);
            book.Opening(A.Cash, 1000);
            for (int day = 1; day <= days; day++)
            {
                for (int item = 0; item < 10; item++)
                {
                    var part = new Part("lot-" + day + "-" + item, "goods-" + item);
                    book.Buy(book.Id("purchase"), 10 + item, part);
                    book.Sell(book.Id("sale"), 15 + item, part);
                }
                book.Journal.Add(new Entry { Id = "seal/" + day, Kind = Kind.Seal, Day = day, Rate = book.Rate });
                book.Day++;
            }
            book.RestoreIndex();
            var files = new Dictionary<string,byte[]>();
            byte[] Read(string key) => files.TryGetValue(key, out var bytes) ? (byte[])bytes.Clone() : null;
            void Write(string key, byte[] bytes) => files.Add(key, (byte[])bytes.Clone());
            string token = "";
            double Median(Action sample)
            {
                for (int i = 0; i < 2; i++) sample();
                var times = new double[15];
                for (int i = 0; i < times.Length; i++)
                {
                    var sw = Stopwatch.StartNew();
                    sample();
                    times[i] = sw.Elapsed.TotalMilliseconds;
                }
                Array.Sort(times);
                return times[7];
            }
            double save = Median(() => { files.Clear(); token = Storage.Encode(book, Write, Read); });
            double repeat = Median(() => Check(Storage.Encode(book, Write, Read) == token, "unstable checkpoint"));
            double load = Median(() => {
                var copy = Storage.Decode(token, book.Run, Read);
                Check(copy.Cash == 1000 + 50 * days && copy.Journal.Count == book.Journal.Count, "restore");
            });
            Console.WriteLine($"Storage benchmark | CLR {Environment.Version}, x64={Environment.Is64BitProcess} | " +
                $"{days} days | {book.Journal.Count} entries | {token.Length} chars | " +
                $"{files.Count} objects, {files.Values.Sum(v => v.Length)} bytes | " +
                $"save {save:F3} ms | repeat {repeat:F3} ms | load {load:F3} ms");
        }
    }
}
