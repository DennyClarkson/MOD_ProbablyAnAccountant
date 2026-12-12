using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace ProbablyAccountant
{
    internal static partial class Economy
    {
        // A service quote is not a payment. Observe the actual usage, rates
        // and available reactor energy during the game's own calculation.
        sealed class QuotedConverter
        {
            internal GameItem Host, Source;
            internal int Units, Row;
            internal float Rate;
            internal bool Eligible, Tied;
            internal decimal Weight;
            internal decimal? Share;
        }

        sealed class PowerQuote
        {
            internal readonly Book Owner = Main.Current;
            internal readonly int Day = Main.Current.Day;
            internal readonly List<QuotedConverter> Rows = new List<QuotedConverter>();
            internal QuotedConverter Pending;
            internal int? Reactor;
            internal bool Invalid, Split;
            internal int Cost;
            internal Entry Invoice;
            internal readonly HashSet<GameItem> Drawn = new HashSet<GameItem>();

            internal bool Current(Book b) => Owner == b && Day == b.Day;

            internal bool Price(int cost)
            {
                if (Invalid || cost < 0 || Pending != null || !Reactor.HasValue || Reactor < 0 ||
                    Rows.Select(r => r.Source).Distinct().Count() != Rows.Count) return false;
                int available = Reactor.Value;
                float total = 0;
                var ordered = Rows.OrderByDescending(r => r.Rate).ToArray();
                foreach (var group in ordered.GroupBy(r => r.Rate))
                {
                    // A rate tie has no durable ordering. If reactor coverage
                    // ends inside a tie, none of its individual shares is known.
                    bool tied = group.Key > 0 && available > 0 && available < group.Sum(r => (long)r.Units)
                        && group.Count(r => r.Units > 0) > 1;
                    foreach (var row in group)
                    {
                        int covered = Math.Min(row.Units, available);
                        available -= covered;
                        float weight = (row.Units - covered) * row.Rate;
                        total += weight;
                        if (float.IsInfinity(total) || total > int.MaxValue) return false;
                        row.Weight = (decimal)weight;
                        row.Tied = tied;
                    }
                }
                decimal sum = Rows.Sum(r => r.Weight);
                // A zero settlement proves no added cost only when the
                // observed usage and reactor coverage also imply zero.
                if (cost == 0 && total == 0 && sum == 0)
                {
                    foreach (var row in Rows) row.Share = 0;
                    return true;
                }
                if (sum <= 0 || Math.Ceiling(total) != cost) return false;
                // Include idle and unsupported machines in the denominator.
                // Cumulative rounding leaves the invoice exact to the cent.
                decimal cumulative = 0, previous = 0;
                foreach (var row in ordered)
                {
                    cumulative += row.Weight;
                    decimal through = decimal.Round(cost * cumulative / sum, 2, MidpointRounding.AwayFromZero);
                    if (!row.Tied) row.Share = through - previous;
                    previous = through;
                }
                Split = Rows.Count(r => r.Weight > 0) > 1;
                Cost = cost;
                return true;
            }
        }

        [ThreadStatic] static PowerQuote quoting, quoted, paidPower;

        [HarmonyPatch(typeof(CurrentConverterHelper), nameof(CurrentConverterHelper.UpdateServiceCost))]
        static class ConverterQuote
        {
            static void Prefix(out PowerQuote __state)
            {
                quoted = null;
                __state = null;
                if (quoting != null) { quoting.Invalid = true; return; }
                if (Main.Current != null) quoting = __state = new PowerQuote();
            }

            static void Postfix(StoreService __0, PowerQuote __state) => Observe("power.quote", b =>
            {
                if (__state != null && __state == quoting && __state.Current(b) &&
                    __0.id == StoreService.CURRENT_CONVERTER_SERVICE && __state.Price(__0.cost))
                    quoted = __state;
            });

            static void Finalizer(PowerQuote __state)
            {
                if (quoting == __state) quoting = null;
            }
        }

        [HarmonyPatch(typeof(CurrentConverterHelper), nameof(CurrentConverterHelper.GetHostUsage))]
        static class ConverterUsage
        {
            static void Postfix(GameItem __0, int __result)
            {
                var q = quoting;
                if (q == null) return;
                if (__0 == null || __result < 0 || q.Pending != null || q.Reactor.HasValue) q.Invalid = true;
                q.Pending = new QuotedConverter { Host = __0, Units = __result, Row = q.Rows.Count };
            }
        }

        [HarmonyPatch(typeof(CurrentConverterHelper), nameof(CurrentConverterHelper.GetRate))]
        static class ConverterRate
        {
            static void Postfix(GameItem __0, float __result)
            {
                var q = quoting;
                if (q == null) return;
                Observe("power.rate", b =>
                {
                    var row = q.Pending;
                    if (row == null || __0 == null || Host(__0) != row.Host || __result < 0 ||
                        float.IsNaN(__result) || float.IsInfinity(__result)) { q.Invalid = true; return; }
                    row.Source = __0;
                    row.Rate = __result;
                    row.Eligible = Held(__0) && Held(row.Host) && MachineHelper.GetBatterySlot(row.Host)?.childItem == __0;
                    q.Rows.Add(row);
                    q.Pending = null;
                });
            }
        }

        [HarmonyPatch(typeof(ReactorHelper), "GetStoreEnergy")]
        static class ConverterReactor
        {
            static void Postfix(int __result)
            {
                if (quoting == null) return;
                if (quoting.Reactor.HasValue) quoting.Invalid = true;
                quoting.Reactor = __result;
            }
        }

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.EndNight))]
        static class ConverterNight
        {
            // Share the existing EndNight patch with the front counter observer.
            static void Prefix() => nightOwner = Main.Current;
            static void Finalizer()
            {
                nightOwner = null;
                ResetPower();
            }
        }

        static void ResetPower()
        {
            quoting = quoted = paidPower = null;
            waterRun = null;
        }

        static void PaidConverter(Book b, Entry invoice, int amount)
        {
            // An unmatched payment still belongs in expenses. Flag only a
            // confirmed production draw that would need an unknown share.
            paidPower = quoted != null && quoted.Current(b) && quoted.Cost == amount ? quoted : new PowerQuote();
            paidPower.Invoice = invoice;
            quoted = null;
        }

        internal sealed class NightCharge
        {
            internal Entry Invoice;
            internal int Row;
            internal decimal? Amount;
            internal bool Split;
            internal void Assign(Book b, string job) => b.AssignConverter(job, Invoice, Row, Amount, Split);
        }

        static NightCharge NightDraw(GameItem source, int units) => Capture("power.night", () =>
        {
            var q = paidPower;
            var b = Main.Current;
            if (q == null || !q.Current(b) || !CurrentConverterHelper.isNightCycle || units <= 0 ||
                !CurrentConverterHelper.IsCurrentConverter(source) || !Held(source) || !q.Drawn.Add(source)) return null;
            var machine = Host(source);
            if (!Held(machine) || MachineHelper.GetBatterySlot(machine)?.childItem != source) return null;
            var row = q.Rows.FirstOrDefault(r => r.Eligible && r.Source == source && r.Host == machine && r.Units == units);
            var charge = new NightCharge { Invoice = q.Invoice, Row = row?.Row ?? -1, Amount = row?.Share, Split = q.Split };
            if (machine.identifier == "moisture_farm" || machine.identifier == "water_purifier") return charge;
            if (row?.Share == 0 || q.Invoice == null) return null;
            // These machines prove production after the draw. Other tracked
            // machines already have a live batch here.
            if (machine.identifier == "furnace" || machine.identifier == "hydroponic") return charge;
            string job = PowerDestination(b, source);
            if (job != null) charge.Assign(b, job);
            return null;
        });
    }
}
