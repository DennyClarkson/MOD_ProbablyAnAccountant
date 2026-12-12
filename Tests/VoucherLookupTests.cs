using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;

namespace ProbablyAccountant
{
    internal static class VoucherLookupTests
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("Voucher lookup: " + message);
        }

        static void History()
        {
            var b = new Book("history", 1);
            const string x = "item/1", y = "item/10";
            int Add(Kind kind, string detail, params string[] lines)
            {
                b.Journal.Add(new Entry {
                    Kind = kind, Day = b.Day, Id = b.Id(kind == Kind.Move ? "wine.water" : "receipt"),
                    Item = detail, Lines = lines.Select(k => new Line {
                        Item = k, Debit = A.Goods, Credit = kind == Kind.Opening ? A.Capital : A.Cash, Amount = 7.255m
                    }).ToList()
                });
                return b.Journal.Count - 1;
            }
            void Pad()
            {
                for (int i = 0; i < 70; i++) Add(Kind.Post, "other");
            }
            int old = Add(Kind.Gift, x + " ×1");
            int gap = Add(Kind.Gap, y);
            int first = Add(Kind.Opening, x + " ×1", x);
            b.Journal[first].Estimated = true;
            int second = Add(Kind.Buy, y + " ×1", y, y);
            int nested = Add(Kind.Gift, y + " ×1 ×2");
            int issue = Add(Kind.Issue, y);
            int seal = Add(Kind.Seal, y);
            b.Day++;
            Pad();
            int fill = Add(Kind.Move, x + " ×1 → " + y);
            b.RestoreIndex();
            Check(b.TransferCost(fill) == 7.255m, "estimated receipt after gap, no rounding");
            Check(b.MentionIndices(y, gap, fill).SequenceEqual(new[] { gap, second, nested, issue, seal }),
                "exact includes gap, notices, seals and quantity prefixes once");
            Check(b.MentionIndices(y + " ×1", 0, fill).SequenceEqual(new[] { second, nested }),
                "full detail or prefix");
            Check(b.MentionIndices(x, 0, fill).SequenceEqual(new[] { old, first }) &&
                !b.MentionIndices("", 0, fill).Any(), "no substring matches");
            Check(b.RelatedBefore(fill, 3).SequenceEqual(new[] { second, first }), "links stop at gap");
            int both = Add(Kind.Post, x + " · " + y);
            int line = Add(Kind.Post, "", x, x);
            Pad();
            int near = Add(Kind.Gift, y);
            int later = Add(Kind.Move, x + " ×1 → " + y);
            Check(b.TransferCost(later) == null && b.TransferCost(fill) == 7.255m,
                "later conflict cannot change an earlier transfer");
            Check(b.RelatedBefore(later, 3).SequenceEqual(new[] { near, line, both }) &&
                b.RelatedBefore(later, 10).SequenceEqual(new[] { near, line, both, fill, second, first }),
                "merge multiple keys newest first, one result per voucher");
            Check(b.MentionIndices(x, first, later).SequenceEqual(new[] { first, fill, both, line }),
                "bounded search after append");

            // Rebuild in place with unchanged count and voucher IDs.
            b.Journal[first].Item = y + " ×1";
            b.Journal[first].Lines[0].Item = y;
            b.RestoreIndex();
            Check(b.TransferCost(fill) == null && !b.MentionIndices(x, gap, fill).Any(), "branch reset");
            b.Journal[first].Item = x + " ×1";
            b.Journal[first].Lines[0].Item = x;
            b.Journal[issue].Item = x;
            b.RestoreIndex();
            Check(b.TransferCost(fill) == null && b.RelatedBefore(fill, 3).SequenceEqual(new[] { second, first }),
                "notice blocks inference but is excluded from related vouchers");
            Add(Kind.Gap, y);
            int zero = Add(Kind.Buy, x+" ×1");
            int poured = Add(Kind.Move,x+" ×1 → "+y);
            b.RestoreIndex();
            Check(b.Journal[zero].FreeReceipt && b.TransferCost(poured)==0,"free purchase remains known after transfer");
            b.Journal[zero].Missing=true;
            b.RestoreIndex();
            Check(!b.Journal[zero].FreeReceipt && b.TransferCost(poured)==null,"a missing source never implies zero");
        }

        // SHA-256 captured with the original backwards scan, before indexing.
        static void Archive(int count, string expectedHash, bool benchmark)
        {
            var b = new Book("test", 1) { Day = count + 1 };
            for (int i = 0; i < count; i++)
            {
                string id = i.ToString(CultureInfo.InvariantCulture);
                string key = "item/" + id + "/water";
                b.Journal.Add(new Entry {
                    Id = "buy/" + id, Day = i + 1, Kind = Kind.Buy, Item = key + " ×1",
                    Lines = { new Line { Debit = A.Goods, Credit = A.Cash, Amount = i + .005m,
                        Flow = Flow.Operating, Item = key } }
                });
                b.Journal.Add(new Entry {
                    Id = "wine.water#" + id, Day = i + 1, Kind = Kind.Move, Item = key + " ×1 → item/b" + id + "/bottle"
                });
            }
            b.RestoreIndex();
            var watch = Stopwatch.StartNew();
            var bytes = LedgerCsv.Export(b, 1, count, k => k, e => e.Id);
            watch.Stop();
            using (var sha = SHA256.Create())
                Check(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "") == expectedHash, "legacy CSV bytes");
            if (benchmark)
                Console.WriteLine($"Legacy CSV: {count} fills, {bytes.Length} bytes, {watch.Elapsed.TotalMilliseconds:F2} ms");
        }

        static void EventCost()
        {
            var b=new Book("trace-cost",1);
            var bottle=new Part("item/398/wine_bottle","wine_bottle");
            var water=new Part("item/114/water","water",1,24);
            var other=new Part("item/115/water","water",1,12);
            var fruit=new Part("item/760/wine_berry","wine_berry");
            var culture=new Part("item/395/yeast","yeast");
            b.Opening(A.Cash,249);
            b.Gift("bottle",bottle);
            b.Buy("two",36,water,other);
            b.Buy("fruit",16,fruit);
            b.Gift("gift",culture);
            b.BottleInputs(b.Id("wine.water"),bottle,new[]{water},false);
            b.BottleInputs(b.Id("wine.start"),bottle,new[]{culture,fruit},true);
            b.Finish(b.Id("wine.finish"),bottle.Key,bottle);
            b.Sell("sale",128,bottle,other);
            Check(b.TraceCost(1,bottle.Key)==0 && b.TraceCost(2,water.Key)==24 && b.TraceCost(2,other.Key)==12
                && b.TraceCost(2,bottle.Key)==null, "receipt and other exact shares");
            Check(b.TraceCost(5,bottle.Key)==24 && b.TraceCost(5,water.Key)==24 &&
                b.TraceCost(6,culture.Key)==0 && b.TraceCost(6,fruit.Key)==16 && b.TraceCost(6,bottle.Key)==40,
                "wine input costs stay distinct from batch cost");
            Check(b.TraceCost(7,bottle.Key)==40 && b.TraceCost(8,bottle.Key)==40 && b.TraceCost(8,other.Key)==12 &&
                b.Journal[8].SaleGross==76, "cost and receipt differ in multi-item sale");
            var meal=new Part("meal","food",1,3);
            b.Buy("food",10,meal);
            b.Start("start","job",meal);
            b.Finish("finish","job",water,other);
            Check(b.TraceCost(10,"job")==10 && b.TraceCost(10,meal.Key)==10 && b.TraceCost(11,"job")==10 &&
                b.TraceCost(11,water.Key)==6.67m && b.TraceCost(11,other.Key)==3.33m, "batch and products");
            b.Gift("gift2",fruit);
            b.Use(b.Id("afterhours.abandon"),fruit,A.Loss);
            Check(b.TraceCost(13,fruit.Key)==0 && b.TraceCost(13,"item/76")==null,"confirmed abandonment");
            b.Import(culture,null);
            b.Sell("unknown",42,culture);
            Check(b.TraceCost(14,culture.Key)==null && b.TraceCost(15,culture.Key)==null &&
                b.TraceCost(-1,culture.Key)==null && b.TraceCost(99,fruit.Key)==null,"no invented zero");
            var device=new Part("device","device",1,40,A.Equipment);
            b.Buy("device",39,device);
            b.Sell("dispose",38,device);
            Check(b.TraceCost(16,device.Key)==39 && b.TraceCost(17,device.Key)==null,
                "asset disposal is outside commodity cost");
            var body=new Part("item/713/toolbox","toolbox");
            var kit=new Part("item/715/kit","kit");
            var machine=new Part("item/714/converter","converter",1,40,A.Equipment);
            var raw=new Part("pool/raw","raw",1,5,A.Raw);
            b.Buy("body",15,body);
            b.Buy("kit",9,kit);
            Check(b.Improve(kit,body) && b.TraceCost(20,body.Key)==9 && b.TraceCost(20,kit.Key)==9,
                "nonposting upgrade under both material and body");
            b.Buy("machine",60,machine);
            b.Buy("raw",5,raw);
            Check(b.Improve(raw,machine) && b.TraceCost(23,machine.Key)==5 && b.TraceCost(23,raw.Key)==5
                && b.TraceCost(23,body.Key)==null,"capitalized material affects just its target");
            b.Gift("scrap",raw);
            Check(b.Improve(raw,body) && b.TraceCost(25,raw.Key)==0 && b.TraceCost(25,body.Key)==0,
                "confirmed zero-cost improvement");
            var c=new Book("credit-cost",1);
            var ticket=new Part("item/77/food_stamp","food_stamp");
            var credit=Book.CommissaryKey;
            c.Buy("stamp",17,ticket);
            c.Move(c.Id("commissary.redeem"),ticket,Book.CommissaryPoints(40));
            c.Move(c.Id("commissary.buy"),Book.CommissaryPoints(12),meal);
            Check(c.TraceCost(1,ticket.Key)==17 && c.TraceCost(1,credit)==17 &&
                c.TraceCost(2,credit)==5.10m && c.TraceCost(2,meal.Key)==5.10m &&
                c.TraceCost(2,ticket.Key)==null && c.Lots[credit].Net==11.90m,"both ends of commissary transfers");
            c.Move(c.Id("commissary.buy"),Book.CommissaryPoints(29),meal);
            Check(c.TraceCost(3,credit)==null,"incomplete point balance");
            c=new Book("free-stamp",1);
            c.Gift("gift",ticket);
            c.Move(c.Id("commissary.redeem"),ticket,Book.CommissaryPoints(30));
            c.Move(c.Id("commissary.buy"),Book.CommissaryPoints(30),meal);
            Check(c.TraceCost(1,credit)==0 && c.TraceCost(2,meal.Key)==0,"free credit has a known zero cost");
            c=new Book("opening-credit",1);
            c.OpenCommissary(40,true);
            Check(c.Journal[0].Estimated && c.TraceCost(0,credit)==30,"estimated upgrade credit");
        }

        internal static void Run()
        {
            History();
            EventCost();
            Archive(100, "D8240713B6FDDB60D71655404BB5EA65CA823B0E2E6A5D1FA1E393BB52EFE4E0", false);
            if (Environment.GetEnvironmentVariable("PA_VOUCHER_BENCHMARK") == "1")
                Archive(3000, "F272C994033489BF554139C4131447DD1CEC4AAC19865178F10FA3F5D704349C", true);
        }
    }
}
