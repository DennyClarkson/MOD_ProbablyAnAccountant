using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace ProbablyAccountant
{
    // The save's token is the sole root of the reachable history. New branches never
    // overwrite old objects, even when saving the same day in the same slot.
    internal static class Storage
    {
        const uint ShellsV1 = 0x014C4853; // SHL + version byte
        const int ChunkSize = 256;
        const int InlineBytes = 2250; // 3000 Base64 characters plus header and SHA-256
        const int MaxBlock = 32 * 1024 * 1024; // uncompressed limit per object
        const string Inline = "pa1i.", External = "pa1e.";
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        public static string Encode(Book book, Action<string,byte[]> write, Func<string,byte[]> read)
        {
            // Avoid building a full second copy of a long journal just to test its size.
            if (book.Journal.Count <= 4 * ChunkSize)
            {
                var whole = Root(book, null);
                if (whole != null && whole.Length <= InlineBytes) return Token(whole);
            }

            // Reuse hashes only for complete, closed chunks of this book.
            // Missing or damaged files must still be regenerated and verified.
            int frozen = book.LastClose(book.Day - 1)?.Next ?? 0;
            var prior = book.SavedRun == book.Run ? book.SavedChunks : null;
            var chunks = new List<string>();
            for (int start = 0; start < book.Journal.Count; start += ChunkSize)
            {
                if (prior != null && chunks.Count < prior.Count && frozen - start >= ChunkSize)
                {
                    string hash = prior[chunks.Count];
                    var bytes = read(PathFor(hash));
                    if (bytes != null && Hash(bytes) == hash)
                    {
                        chunks.Add(hash);
                        continue;
                    }
                }
                var block = Pack(w =>
                {
                    w.Write(book.Run);
                    w.Write(start);
                    WriteEntries(w, book.Journal, start, Math.Min(ChunkSize, book.Journal.Count - start));
                });
                chunks.Add(Store(block, write, read));
            }
            var root = Root(book, chunks);
            string token = root.Length <= InlineBytes ? Token(root) : External + Store(root, write, read);
            book.SavedChunks = chunks.GetRange(0, frozen / ChunkSize);
            book.SavedRun = book.Run;
            return token;
        }

        // A missing external block may be restored only after the game has
        // advanced. Bind the first failed load day to this exact save token.
        // Catching up to a future branch must never make that branch eligible.
        internal static string RecoveryMark(string token,int day)
        {
            Require(!string.IsNullOrEmpty(token) && day>0);
            string body="v2."+Hash(Utf8.GetBytes(token))+"."+
                day.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return body+"."+Hash(Utf8.GetBytes(body));
        }

        internal static int RecoveryDay(string token,string mark,int gameDay)
        {
            Require(gameDay>0);
            if(string.IsNullOrEmpty(mark)) return gameDay;
            // Check both the token digest and the day before deciding whether
            // this limit applies. The prefix prevents a truncated v2 marker
            // from being mistaken for a valid, unchecksummed legacy marker.
            if(mark.StartsWith("v2.",StringComparison.Ordinal))
            {
                Require(mark.Length>=134 && mark.Length<=143 && mark[mark.Length-65]=='.');
                string body=mark.Substring(0,mark.Length-65);
                Require(Hash(Utf8.GetBytes(body))==mark.Substring(mark.Length-64));
                mark=body.Substring(3);
            }
            // Only a well-formed mark can belong to a different checkpoint.
            // Treating a damaged digest as unrelated could revive a future branch.
            Require(mark.Length>=66 && mark.Length<=75 && mark[64]=='.');
            string digest=mark.Substring(0,64), text=mark.Substring(65);
            Require(ValidHash(digest) && text[0]!='0' && text.All(c=>c>='0' && c<='9'));
            Require(int.TryParse(text,System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,out int day) && day>0);
            return digest==Hash(Utf8.GetBytes(token)) ? Math.Min(day,gameDay) : gameDay;
        }

        public static Book RestoreForDay(string token, string run, int day, Func<string,byte[]> read,
            Action detachFuture)
        {
            Require(day >= 1);
            // Validate the entire history before changing the active reference. Missing
            // blocks or an invalid journal must keep their original token for recovery.
            var book = Decode(token, run, read);
            if (book.Day <= day) return book;
            detachFuture();
            return null;
        }

        public static Book Decode(string token, string expectedRun, Func<string,byte[]> read)
        {
            Require(token != null && token.Length <= 3072 && token.Length >= External.Length + 64);
            byte[] root;
            if (token.StartsWith(External, StringComparison.Ordinal))
                root = Fetch(token.Substring(External.Length), read);
            else
            {
                Require(token.StartsWith(Inline, StringComparison.Ordinal) &&
                    token.Length > Inline.Length + 65 && token[Inline.Length + 64] == '.');
                root = Convert.FromBase64String(token.Substring(Inline.Length + 65));
                Require(Token(root) == token);
            }

            Book book;
            using (var r = Open(root))
            {
                string run = r.ReadString();
                Require(run == expectedRun);
                book = new Book(run, r.ReadInt32()) {
                    Day = r.ReadInt32(), Impairment = r.ReadBoolean(),
                    AssetLife = r.ReadInt32(), Rate = r.ReadDecimal()
                };
                Require(book.Day >= book.First);
                int lots = Count(r);
                var ordered = new List<string>();
                for (int i = 0; i < lots; i++)
                {
                    string key = r.ReadString();
                    var lot = new Lot {
                        Type = Text(r), Account = (A)r.ReadByte(),
                        Qty = r.ReadDecimal(), Cost = r.ReadDecimal(), Reserve = r.ReadDecimal(),
                        Missing = r.ReadBoolean(), Estimated = r.ReadBoolean(),
                        Life = r.ReadInt32(), Used = r.ReadInt32()
                    };
                    Require(!string.IsNullOrWhiteSpace(key) && lot.Account <= A.Shop &&
                        lot.Qty > 0 && lot.Reserve >= 0 && lot.Cost >= lot.Reserve);
                    book.Lots.Add(key, lot);
                    ordered.Add(key);
                }
                int total = Count(r);
                if (!r.ReadBoolean()) ReadEntries(r, book, total);
                else for (int start = 0; start < total; start += ChunkSize)
                {
                    using var block = Open(Fetch(r.ReadString(), read));
                    Require(block.ReadString() == run && block.ReadInt32() == start);
                    ReadEntries(block, book, Math.Min(ChunkSize, total - start));
                    End(block);
                }
                // Old roots end here. The optional trailer refers to the
                // original on-disk order, independent of dictionary ordering.
                if (r.BaseStream.Position != r.BaseStream.Length)
                {
                    Require(r.BaseStream.Length - r.BaseStream.Position >= 8 && r.ReadUInt32() == ShellsV1);
                    int count = Count(r);
                    Require(count > 0 && count <= lots && r.BaseStream.Length - r.BaseStream.Position == count * 36L);
                    int last = -1;
                    for (int i = 0; i < count; i++)
                    {
                        int index = r.ReadInt32();
                        Require(index > last && index < lots);
                        string key = ordered[index];
                        var lot = book.Lots[key];
                        var shell = new BottleCost(r.ReadDecimal(), r.ReadDecimal());
                        Require(key.StartsWith("item/", StringComparison.Ordinal) && shell.Fits(lot));
                        lot.Shell = shell;
                        last = index;
                    }
                }
                End(r);
            }
            book.RestoreIndex();
            return book;
        }

        static byte[] Root(Book b, List<string> chunks) => Pack(w =>
        {
            w.Write(b.Run); w.Write(b.First); w.Write(b.Day);
            w.Write(b.Impairment); w.Write(b.AssetLife); w.Write(b.Rate);
            w.Write(b.Lots.Count);
            var shells = new List<(int Index, BottleCost Shell)>();
            int index = 0;
            foreach (var key in b.Lots.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                var lot = b.Lots[key];
                if (lot.Shell.HasValue)
                {
                    Require(key.StartsWith("item/", StringComparison.Ordinal) && lot.Shell.Value.Fits(lot));
                    shells.Add((index, lot.Shell.Value));
                }
                index++;
                w.Write(key); Text(w, lot.Type); w.Write((byte)lot.Account);
                w.Write(lot.Qty); w.Write(lot.Cost); w.Write(lot.Reserve);
                w.Write(lot.Missing); w.Write(lot.Estimated); w.Write(lot.Life); w.Write(lot.Used);
            }
            w.Write(b.Journal.Count);
            w.Write(chunks != null);
            if (chunks == null) WriteEntries(w, b.Journal, 0, b.Journal.Count);
            else foreach (string hash in chunks) w.Write(hash);
            // Leave roots without a split and all journal chunks byte-compatible.
            if (shells.Count == 0) return;
            w.Write(ShellsV1);
            w.Write(shells.Count);
            foreach (var pair in shells)
            {
                w.Write(pair.Index);
                w.Write(pair.Shell.Cost);
                w.Write(pair.Shell.Reserve);
            }
        }, probingWhole: chunks == null);

        static void WriteEntries(BinaryWriter w, List<Entry> entries, int start, int count)
        {
            for (int i = start; i < start + count; i++)
            {
                var e = entries[i];
                w.Write(e.Day); w.Write(e.Id); Text(w, e.Item); w.Write((byte)e.Kind);
                w.Write(e.Estimated); w.Write(e.Missing); w.Write(e.Impairment);
                // v1 uses one optional decimal. A seal and a transfer are
                // mutually exclusive and old readers only value seals.
                decimal? value = e.CanTransfer ? e.InternalCost : e.Valuation;
                w.Write(e.Rate); w.Write(value.HasValue);
                if (value.HasValue) w.Write(value.Value);
                w.Write(e.Model); w.Write(e.Lines.Count);
                foreach (var line in e.Lines)
                {
                    w.Write((byte)line.Debit); w.Write((byte)line.Credit);
                    w.Write(line.Amount); w.Write((byte)line.Flow); Text(w, line.Item);
                }
            }
        }

        static void ReadEntries(BinaryReader r, Book book, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var e = new Entry {
                    Day = r.ReadInt32(), Id = r.ReadString(), Item = Text(r), Kind = (Kind)r.ReadByte(),
                    Estimated = r.ReadBoolean(), Missing = r.ReadBoolean(), Impairment = r.ReadBoolean(),
                    Rate = r.ReadDecimal()
                };
                Require(e.Kind <= Kind.Base);
                decimal? value = r.ReadBoolean() ? r.ReadDecimal() : (decimal?)null;
                if (e.CanTransfer)
                {
                    Require(!(value < 0));
                    e.InternalCost = value;
                }
                else e.Valuation = value;
                e.Model = r.ReadInt32();
                int lines = Count(r);
                for (int j = 0; j < lines; j++)
                {
                    var line = new Line {
                        Debit = (A)r.ReadByte(), Credit = (A)r.ReadByte(),
                        Amount = r.ReadDecimal(), Flow = (Flow)r.ReadByte(), Item = Text(r)
                    };
                    Require(line.Debit <= A.Shop && line.Credit <= A.Shop && line.Flow <= Flow.Unclassified);
                    e.Lines.Add(line);
                }
                book.Journal.Add(e);
            }
        }

        static void Text(BinaryWriter w, string value)
        {
            w.Write(value != null);
            if (value != null) w.Write(value);
        }
        static string Text(BinaryReader r) => r.ReadBoolean() ? r.ReadString() : null;

        static byte[] Pack(Action<BinaryWriter> encode, bool probingWhole = false)
        {
            using var plain = new MemoryStream();
            using (var writer = new BinaryWriter(plain, Utf8, true))
                encode(writer);
            // A small journal with unusually long descriptions may exceed the
            // maximum as a single object, but still fit in separate chunks.
            if (probingWhole && plain.Length > MaxBlock) return null;
            Require(plain.Length <= MaxBlock);
            using var output = new MemoryStream();
            using (var gzip = new GZipStream(output, CompressionMode.Compress, true))
                plain.WriteTo(gzip);
            return output.ToArray();
        }

        static BinaryReader Open(byte[] bytes)
        {
            using var gzip = new GZipStream(new MemoryStream(bytes, false), CompressionMode.Decompress);
            var plain = new MemoryStream();
            byte[] buffer = new byte[8192];
            int count;
            while ((count = gzip.Read(buffer, 0, buffer.Length)) != 0)
            {
                Require(plain.Length + count <= MaxBlock);
                plain.Write(buffer, 0, count);
            }
            plain.Position = 0;
            return new BinaryReader(plain, Utf8);
        }

        static string Token(byte[] bytes) => Inline + Hash(bytes) + "." + Convert.ToBase64String(bytes);
        static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
        static bool ValidHash(string hash) => hash.Length == 64 &&
            hash.All(c => (c >= 'a' && c <= 'f') || (c >= '0' && c <= '9'));
        static string PathFor(string hash)
        {
            Require(ValidHash(hash));
            return "ledger/v1/" + hash + ".gz";
        }
        static string Store(byte[] bytes, Action<string,byte[]> write, Func<string,byte[]> read)
        {
            string hash = Hash(bytes), path = PathFor(hash);
            var check = read(path);
            if (check != null && Hash(check) == hash) return hash;
            write(path, bytes);
            check = read(path);
            Require(check != null && Hash(check) == hash);
            return hash;
        }
        static byte[] Fetch(string hash, Func<string,byte[]> read)
        {
            var bytes = read(PathFor(hash));
            Require(bytes != null && Hash(bytes) == hash);
            return bytes;
        }
        static int Count(BinaryReader r)
        {
            int n = r.ReadInt32();
            Require(n >= 0 && n <= int.MaxValue - ChunkSize);
            return n;
        }
        static void End(BinaryReader r) => Require(r.BaseStream.Position == r.BaseStream.Length);
        static void Require(bool ok)
        {
            if (!ok) throw new InvalidDataException("Invalid or incomplete ledger checkpoint");
        }
    }
}
