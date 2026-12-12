using System;
using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        sealed class Farm
        {
            internal readonly GameItem Device, Seed, Bottle;
            internal readonly PlantHarvestContext Context;
            internal readonly string Job;

            internal Farm(int id = 11, int seedCost = 9)
            {
                Device = Stock.Add("hydroponic", uniqueId: id);
                Device.machine = true;
                Device.seedSlot = new GameSlotInventory { parent = Device };
                Device.waterSlot = new GameSlotInventory { parent = Device };
                Device.outputSlot = new GameGridInventory { parent = Device };
                Seed = Device.seedSlot.Add("seed", uniqueId: id + 1);
                Seed.tags[HydroponicHelper.ASSOCIATED_HYDROPONIC_ID] = id;
                Seed.tags[HydroponicHelper.GROWING_PROGRESS_INT] = 0;
                Bottle = Device.waterSlot.Add("bottle", 1, 15, id + 2);
                Bottle.volume = 100;
                Bottle.containerPrice = 5;
                EmporiumEntry.Instance.aliases.AddRange(new[] { Seed, Bottle });
                Context = new PlantHarvestContext { hydroponic = Device, seed = Seed, output = Device.outputSlot };
                Job = "grow/" + id + "/" + Seed.uniqueId;
                Main.Current.Gift("machine/" + id, Economy.Describe(Device));
                Buy(Seed, seedCost);
                Buy(Bottle, 20);
            }

            internal object Begin()
            {
                object[] args = { Seed, Device, null };
                CraftHook("Grow", "Prefix", args);
                return args[2];
            }

            internal void End(object state)
            {
                CraftHook("Grow", "Postfix", state);
                CraftHook("Grow", "Postfix", state);
                CraftHook("Grow", "Finalizer", state);
            }

            internal GameItem Emit(string id, int value)
            {
                var item = new GameItemElement { identifier = id, unitCount = 1, unitValue = value };
                CraftHook("Deliver", "Prefix", Context, item);
                item.MoveTo(Stock);
                return item;
            }

            internal void Tick(int water, bool finish = false, bool keep = false, Action interrupt = null)
            {
                var state = Begin();
                if (water > 0)
                {
                    CraftHook("GrowWater", "Prefix", Device);
                    Bottle.volume -= water;
                    Bottle.unitValue = 15 * Bottle.volume / 100;
                    CraftHook("GrowWater", "Postfix", Device);
                }
                Seed.tags[HydroponicHelper.GROWING_PROGRESS_INT]++;
                if (finish)
                {
                    Emit("fruit", 20);
                    Emit("copy", 10);
                    if (keep)
                    {
                        Seed.tags[HydroponicHelper.GROWING_PROGRESS_INT] = 0;
                        CraftHook("Restart", "Postfix", Seed, Device);
                    }
                    else Seed.Destroy();
                }
                interrupt?.Invoke();
                End(state);
            }

            internal void Clear(bool destroy)
            {
                object[] args = { Device, null };
                CraftHook("ClearPlant", "Prefix", args);
                if (destroy) Seed.Destroy();
                CraftHook("ClearPlant", "Postfix", args[1]);
                CraftHook("ClearPlant", "Postfix", args[1]);
            }

            internal void Draw()
            {
                var source = ConverterFor(Device);
                QuotePower(2, 0, (source, 2, 1f));
                PayPower(2);
                object[] args = { Device, Device.batterySlot, null };
                CraftHook("GrowDraw", "Prefix", args);
                UseConverter(source, 2);
                CraftHook("GrowDraw", "Postfix", true, args[2]);
                CraftHook("GrowDraw", "Finalizer", args[2]);
            }
        }

        static void GrowingReplay()
        {
            var b = Start();
            var f = new Farm();
            f.Draw();
            f.Tick(20);
            EndPowerNight();
            Economy.Audit(b);
            Check(b.Lots[f.Job].Net == 5 && b.Lots[f.Job].Qty == 1 && b.Lots[Economy.Key(f.Bottle)].Net == 17 &&
                b.Balance(A.Expense) == 0 && b.Cash == 69, "measured water and night invoice enter growing WIP once");
            b.Close(1, Store.playerCash);
            var saved = b;
            b = Reload(saved);
            f.Tick(0, finish: true);
            Check(!b.Lots.ContainsKey(f.Job) && !b.Lots.ContainsKey(Economy.Key(f.Seed)) &&
                b.Lots["pool/fruit"].Net == 9.33m && b.Lots["pool/copy"].Net == 4.67m &&
                b.Journal.Count(x => x.Kind == Kind.Finish) == 1, "cross-day growth consumes one seed and splits 14 by BASE");
            b.Sell("immediate", 18, new Part("pool/fruit", "fruit"));
            Check(b.Balance(A.Cost) == 9.33m, "harvest basis available before inventory audit");
            b = Reload(saved);
            Check(b.Lots[f.Job].Net == 5 && !b.Lots.ContainsKey("pool/fruit") && !b.Journal.Any(e => e.Id == "immediate"),
                "rollback restores original growth checkpoint without later harvest or sale");
            // Restore the game side independently of the mod checkpoint.
            var replacement = f.Device.seedSlot.Add("seed", uniqueId: f.Seed.uniqueId);
            replacement.tags[HydroponicHelper.ASSOCIATED_HYDROPONIC_ID] = f.Device.uniqueId;
            replacement.tags[HydroponicHelper.GROWING_PROGRESS_INT] = 1;
            object[] clear = { f.Device, null };
            CraftHook("ClearPlant", "Prefix", clear);
            replacement.Destroy();
            CraftHook("ClearPlant", "Postfix", clear[1]);
            Check(b.Balance(A.Loss) == 14 && !b.Lots.ContainsKey(f.Job) && !b.Lots.ContainsKey("pool/fruit"),
                "alternate rollback branch clears restored batch with new game instance references");

            b = Start();
            f = new Farm();
            f.Tick(20, true, true);
            f.Tick(20, true, true);
            Check(b.Lots[Economy.Key(f.Seed)].Net == 9 && b.Lots["pool/fruit"].Net == 4 &&
                b.Lots["pool/copy"].Net == 2 && b.Lots[Economy.Key(f.Bottle)].Net == 14 &&
                b.Balance(A.Wip) == 0, "repeated harvest charges water each time and retains the original seed");
            f.Tick(60);
            f.Clear(false);
            Check(b.Lots[f.Job].Net == 9 && b.Lots[Economy.Key(f.Bottle)].Net == 5 &&
                b.Lots[Economy.Key(f.Bottle)].Qty == 1, "empty container retained and unsuccessful clear leaves WIP intact");
            f.Clear(true);
            Check(b.Balance(A.Loss) == 18 && !b.Lots.ContainsKey(f.Job) && !b.Lots.ContainsKey(Economy.Key(f.Seed)),
                "confirmed clear expenses seed and remaining WIP exactly once");

            b = Start();
            f = new Farm();
            f.Tick(0, true, true);
            Check(b.Lots["pool/fruit"].Net == 20 && b.Balance(A.Suspense) == -30 && b.Journal.Last().Kind == Kind.Base,
                "retained seed without draw evidence uses actual output BASE");
            b = Start();
            f = new Farm(seedCost: 0);
            f.Tick(0, true);
            Check(b.Lots["pool/fruit"].Net == 0 && b.Journal.Last().Kind == Kind.Finish, "known free spent seed stays zero");

            b = Start();
            f = new Farm();
            f.Tick(20);
            f.Context.hydroponic = Stock.Add("other");
            f.Tick(0, true, true);
            Check(!b.Lots.ContainsKey("pool/fruit") && b.Balance(A.Suspense) == 3 && b.Balance(A.Wip) == 0,
                "foreign harvest context cannot absorb a prior batch");
            b = Start();
            f = new Farm();
            f.Tick(20);
            f.Seed.MoveTo(Stock);
            Economy.Audit(b);
            Check(!b.Lots.ContainsKey(f.Job) && b.Balance(A.Suspense) == 3, "orphaned growth WIP reviewed during audit");

            b = Start();
            f = new Farm();
            f.Tick(20);
            f.Seed.tags[HydroponicHelper.GROWING_PROGRESS_INT] = 4;
            f.Tick(20, true);
            Check(b.Balance(A.Suspense) == 3 && b.Lots["pool/fruit"].Net == 8 && b.Lots["pool/fruit"].Missing,
                "progress mismatch isolates stale cost and flags incomplete basis");
            b = Start();
            f = new Farm();
            f.Draw();
            UnityEngine.Time.frameCount++;
            f.Tick(20, true);
            EndPowerNight();
            Check(b.Balance(A.Expense) == 2 && b.Lots["pool/fruit"].Net == 8, "late draw cannot fund a harvest");
            b = Start();
            f = new Farm();
            var slot = f.Device.batterySlot = new GameSlotInventory { parent = f.Device };
            var cell = slot.Add("battery", uniqueId: 70);
            cell.charge = 1;
            b.Gift("shell", Economy.Describe(cell));
            b.Buy("charge", 3, Economy.Components(cell).Single(p => p.Account == A.Energy));
            Store.playerCash -= 3;
            object[] cycle = { f.Device, slot, null }, meter = { cell, null };
            CraftHook("GrowDraw", "Prefix", cycle);
            CraftHook("BatteryDraw", "Prefix", meter);
            cell.charge--;
            CraftHook("BatteryDraw", "Postfix", cell, 1, true, meter[1]);
            CraftHook("GrowDraw", "Postfix", true, cycle[2]);
            CraftHook("GrowDraw", "Finalizer", cycle[2]);
            f.Tick(20, true, true);
            Check(b.Balance(A.Expense) == 0 && b.Balance(A.Energy) == 0 && b.Cash == 68 &&
                b.Lots["pool/fruit"].Net == 4 && b.Lots["pool/copy"].Net == 2,
                "measured battery energy and water allocated once to retained-seed outputs");
            b = Start();
            f = new Farm();
            f.Tick(20, true, true, () => Stock.childItems.Last().Destroy());
            Check(!b.Lots.ContainsKey("pool/fruit") && b.Journal.Last().Kind == Kind.Issue &&
                b.Balance(A.Suspense) == 3 && b.Lots[Economy.Key(f.Bottle)].Net == 17,
                "one lost delivery isolates water cost and blocks allocation to surviving outputs");
            b = Start();
            f = new Farm();
            var other = new Farm(31);
            f.Draw();
            other.Tick(20);
            f.Tick(20);
            EndPowerNight();
            Check(b.Lots[f.Job].Net == 3 && b.Lots[other.Job].Net == 3 && b.Balance(A.Expense) == 2,
                "interleaved machines cannot inherit an unmatched power draw");
            b = Start();
            f = new Farm();
            var state = f.Begin();
            CraftHook("GrowWater", "Prefix", f.Device);
            f.Bottle.MoveTo(Stock);
            f.Device.waterSlot.Add("bottle", uniqueId: 44).volume = 80;
            CraftHook("GrowWater", "Postfix", f.Device);
            f.Seed.tags[HydroponicHelper.GROWING_PROGRESS_INT]++;
            f.End(state);
            Check(b.Lots[f.Job].Missing && b.Lots[f.Job].Net == 0 && b.Lots[Economy.Key(f.Bottle)].Net == 20,
                "replacement bottle cannot prove a volume decrease");
            b = Start();
            f = new Farm();
            f.Tick(20, true, true, () => { Economy.Reset(); b = Reload(b); });
            Check(!b.Lots.ContainsKey("pool/fruit") && b.Lots[Economy.Key(f.Bottle)].Net == 20,
                "reset during delivery discards in-flight observations");
        }
    }
}
