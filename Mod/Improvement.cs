using System;

namespace ProbablyAccountant
{
    // Observe the outer Target call. Module expansion consumes its kit after
    // ExpandModule returns. A packed unit runs Target again on a detached
    // proxy, then the original pack shrinks only if that proxy was consumed.
    internal sealed class Improvement
    {
        readonly Book owner = Main.Current;
        readonly int position = Main.Current.Journal.Count;
        readonly GameItem material, contact, target;
        readonly Part input, body;
        readonly GameInventory origin;
        readonly Repair repair;
        readonly string counter;
        readonly int expected, output, materialId, increment;
        readonly decimal units, liquid;
        readonly int? volume;
        readonly bool packed, eligible;
        bool done;

        static bool Present(GameItem item) => item is GameItemElement e && !e.IsDestroyed()
            && item.parentInventory?.childItems.Contains(item) == true && GeneralHelper.IsItemEffectivelyOwned(item);

        // GetTagReadonly initializes missing tags. ReadTagInt observes an
        // absent first module/battery level as zero without creating a tag.
        static string Counter(string source, GameItem material, GameItem item, out int step, out int limit)
        {
            step = 1;
            limit = int.MaxValue;
            if ((source == "scrap_metal" || source == "metal_ingot")
                && item.identifier == WaterTankHelper.IDENTIFIER && WaterTankHelper.IsTank(item)
                && item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG))
            {
                // Convert only after applying the game's purity table. Reading a
                // missing purity via GetIngotMl would initialize a tag.
                int ml = source == "scrap_metal" ? WaterTankHelper.SCRAP_ML :
                    material.IsTag(IngotPurityHelper.INGOT_PURITY_TAG) ? WaterTankHelper.GetIngotMl(material) :
                    WaterTankHelper.INGOT_ML_DEFAULT;
                step = ml * 1000;
                limit = WaterTankHelper.MAX_ML * 1000;
                return WaterHelper.LIQUID_CONTAINER_CAPACITY;
            }
            // The eight equipment helpers still handle loose parts. The
            // detached proxy of a packed part cannot prove consumption.
            if (material.IsTag(MaterialCompactorHelper.COMPACTED_TAG)
                && (source == "scrap_metal" || source == "common_electronic"))
            {
                bool scrap = source == "scrap_metal";
                if (item.IsTag(MachineFridge.FRIDGE_TAG))
                {
                    limit = MachineFridge.FRIDGE_MAX_UPGRADES;
                    return scrap ? MachineFridge.FRIDGE_STORAGE_UPGRADE_COUNT_TAG : MachineFridge.FRIDGE_POWER_UPGRADE_COUNT_TAG;
                }
                if (item.IsTag(MachineRAS.RAS_TAG))
                {
                    limit = scrap ? MachineRAS.MAX_SIZE_UPGRADES : MachineRAS.MAX_POWER_UPGRADES;
                    return scrap ? MachineRAS.RAS_WIDTH_UPGRADE_COUNT_TAG : MachineRAS.RAS_POWER_UPGRADE_COUNT_TAG;
                }
                if (!scrap && item.IsTag(ReactorHelper.REACTOR_TAG)) return ReactorUpgradeGraph.POINTS_INT;
                if (!scrap && (item.identifier == "vending_machine_core" || item.identifier == "vending_fountain_core"))
                {
                    step = VendingMachineHelper.ATTRACTIVENESS_PER_UPGRADE;
                    limit = VendingMachineHelper.MAX_ATTRACTIVENESS;
                    return VendingMachineHelper.VENDING_ATTRACTIVENESS;
                }
            }
            switch (source)
            {
                case "metal_ingot":
                    if (item.identifier == "animal_cage" && item.IsTag(AnimalCage.CAGE_TAG))
                    {
                        limit = AnimalCage.MAX_SIZE;
                        return AnimalCage.CAGE_SIZE_TAG;
                    }
                    break;
                case "common_electronic":
                    if (item.identifier == "vacuum_robot")
                    {
                        limit = 1;
                        return HusbandryHelper.VACUUM_INCINERATOR_UPGRADED_TAG;
                    }
                    if (item.identifier == "bottle_printer")
                    {
                        limit = 9;
                        return MachineBottlePrinter.PRINTER_UPGRADE_COUNT_TAG;
                    }
                    if (item.identifier == "current_converter" && CurrentConverterHelper.IsCurrentConverter(item))
                    {
                        limit = CurrentConverterHelper.MAX_UPGRADES;
                        return CurrentConverterHelper.CURRENT_CONVERTER_UPGRADE_COUNT_INT;
                    }
                    if (item.identifier == "metal_scanner")
                    {
                        step = 5;
                        limit = ScavHelper.SCAV_SCANNER_MAX_DOUBLE_CHANCE;
                        return ScavHelper.SCAV_SCANNER_DOUBLE_CHANCE;
                    }
                    if (item.identifier == "repackager" && RepackagerHelper.IsRepackager(item))
                    {
                        limit = RepackagerHelper.MAX_UPGRADES;
                        return RepackagerHelper.POWER_UPGRADE_COUNT_INT;
                    }
                    break;
                case "scrap_metal":
                    if (item.identifier == "toolbox" && item.IsTag(ToolboxHelper.TOOLBOX_TAG))
                    {
                        limit = ToolboxHelper.TOOLBOX_MAX_SLOTS;
                        return ToolboxHelper.TOOLBOX_UNLOCKED_SLOTS_INT;
                    }
                    if (item.identifier == "repackager" && RepackagerHelper.IsRepackager(item))
                    {
                        limit = RepackagerHelper.MAX_UPGRADES;
                        return RepackagerHelper.HEAT_UPGRADE_COUNT_INT;
                    }
                    break;
                case "storage_bay_expansion_kit":
                    if (item.identifier == "storage_bay" || item.identifier == "storage_bay_chem"
                        || item.identifier == "storage_bay_large")
                    {
                        step = item.identifier == "storage_bay_large" ? 1 : 2;
                        limit = StorageExpansionHelper.MAX_TABS - 1;
                        return StorageExpansionHelper.STORAGE_EXPANSION_TABS_INT;
                    }
                    break;
                case "module_bay_expansion_kit":
                    if (item.IsTag(MachineHelper.STANDARD_MACHINE_TAG))
                    {
                        limit = 2;
                        return MachineHelper.MODULE_UPGRADE_STAGE_INT;
                    }
                    break;
                case "hypertech_electronic":
                    if (item.identifier == "energy_credit_hyp" && HypertechBatteryHelper.IsHypertechBattery(item))
                        return HypertechBatteryHelper.HYPERTECH_BATTERY_UPGRADE_COUNT_INT;
                    break;
            }
            return null;
        }

        static string Source(GameItem item) => MaterialCompactorHelper.KindOfCompacted(item)?.materialId ?? item.identifier;

        internal static Improvement Begin(GameItem item, GameItem other)
        {
            if (item?.parentInventory == null || other == null || other == item) return null;
            string source = Source(item);
            var repair = Repair.Begin(source, other);
            string tag = Counter(source, item, other, out int step, out int limit);
            if ((tag == null && repair == null) || !Present(item)) return null;
            return new Improvement(item, other, tag, step, limit, repair);
        }

        Improvement(GameItem item, GameItem other, string tag, int step, int limit, Repair repair)
        {
            this.repair = repair;
            material = item;
            materialId = item.uniqueId;
            increment = step;
            origin = item.parentInventory;
            contact = other;
            target = tag == VendingMachineHelper.VENDING_ATTRACTIVENESS ? Economy.Host(other) : other;
            input = Economy.Describe(item);
            if (target == null) return;
            body = Economy.Describe(target);
            packed = item.IsTag(MaterialCompactorHelper.COMPACTED_TAG);
            counter = tag;
            int level = repair == null ? Level() : 0;
            expected = (int)Math.Min(limit, (long)level + step);
            output = target.ReadTagInt(HypertechBatteryHelper.HYPERTECH_BATTERY_OUTPUT_INT);
            if (tag == WaterHelper.LIQUID_CONTAINER_CAPACITY)
            {
                volume = WaterHelper.GetCurrentCapacityUL(target);
                liquid = target.unitValue;
                if (level < WaterTankHelper.START_ML * 1000 || level % 1000 != 0 || volume < 0 || volume > level) return;
            }
            bool equipment = repair?.Reactor == true || tag == MachineHelper.MODULE_UPGRADE_STAGE_INT
                || tag == MachineFridge.FRIDGE_STORAGE_UPGRADE_COUNT_TAG
                || tag == MachineFridge.FRIDGE_POWER_UPGRADE_COUNT_TAG || tag == MachineRAS.RAS_WIDTH_UPGRADE_COUNT_TAG
                || tag == MachineRAS.RAS_POWER_UPGRADE_COUNT_TAG || tag == ReactorUpgradeGraph.POINTS_INT
                || tag == VendingMachineHelper.VENDING_ATTRACTIVENESS;
            if (repair != null && (!repair.Eligible || tag != null)) return;
            if (level < 0 || level >= limit || (tag == ToolboxHelper.TOOLBOX_UNLOCKED_SLOTS_INT
                && level < ToolboxHelper.TOOLBOX_START_SLOTS) || item.unitCount != 1
                || (tag == AnimalCage.CAGE_SIZE_TAG && level < AnimalCage.STARTING_HEIGHT)
                || item.FindAllChildItems().Count != 0 || (packed
                    ? item.ReadTagInt(MaterialCompactorHelper.COMPACTED_COUNT_INT) != input.Qty : input.Qty != 1)
                || body.Account != (equipment ? A.Equipment : A.Goods)
                || !SameBody() || !owner.Lots.TryGetValue(input.Key, out var lot)) return;
            units = CountStock(true);
            eligible = units == lot.Qty && units >= input.Qty;
        }

        int Level() => counter == HusbandryHelper.VACUUM_INCINERATOR_UPGRADED_TAG
            ? (target.IsTag(counter) ? 1 : 0) : target.ReadTagInt(counter);

        bool SameBody() => Present(target) && target.uniqueId > 0 && target.unitCount == 1
            && (counter != VendingMachineHelper.VENDING_ATTRACTIVENESS || Present(contact)
                && Economy.Host(contact) == target && contact.identifier == target.identifier + "_core")
            && target.mayStackItemFunc == null && Economy.Key(target) == body.Key
            && target.IsGameItemType(TypeHelper.MACHINE) == (body.Account == A.Equipment);

        // A replacement, duplicate body or second removal sharing the pool
        // makes the consumed cost ambiguous even when the source was destroyed.
        decimal CountStock(bool materialPresent)
        {
            int bodies = 0;
            decimal count = 0;
            bool found = false;
            foreach (var item in Economy.Stock())
            {
                if (item.uniqueId == target.uniqueId)
                {
                    if (item != target) return -1;
                    bodies++;
                }
                if (item == material) found = true;
                if (item.identifier == input.Type && Economy.Key(item) == input.Key) count += Economy.Quantity(item);
            }
            return bodies == 1 && found == materialPresent ? count : -1;
        }

        bool Confirmed() => repair != null ? repair.Confirm(Source(material), target) :
            Counter(Source(material), material, contact, out int step, out _) == counter && step == increment
            && Level() == expected && (!volume.HasValue || volume == WaterHelper.GetCurrentCapacityUL(target))
            && (counter != HypertechBatteryHelper.HYPERTECH_BATTERY_UPGRADE_COUNT_INT ||
                output > 0 && target.ReadTagInt(HypertechBatteryHelper.HYPERTECH_BATTERY_OUTPUT_INT)
                    == (long)output + HypertechBatteryHelper.OUTPUT_UPGRADE_STEP);

        internal void End(GameItem item, GameItem other)
        {
            if (done) return;
            done = true;
            Economy.Observe(repair == null ? "upgrade.check" : "repair.check", b =>
            {
                if (owner != b) return;
                bool gone = material is GameItemElement e && e.IsDestroyed() && material.parentInventory == null
                    && !origin.childItems.Contains(material);
                bool kept = Present(material) && material.parentInventory == origin;
                decimal left = kept ? Economy.Quantity(material) : gone ? 0 : -1;
                bool same = material.uniqueId == materialId && Economy.Key(material) == input.Key;
                if (kept && left == input.Qty && same) return;
                bool matched = eligible && item == material && other == contact && b.Journal.Count == position
                    && same && left == input.Qty - 1 && (gone || packed && material.IsTag(MaterialCompactorHelper.COMPACTED_TAG)
                        && material.ReadTagInt(MaterialCompactorHelper.COMPACTED_COUNT_INT) == left)
                    && SameBody() && Confirmed() && CountStock(!gone) == units - 1;
                input.Qty = 1;
                bool posted = matched && (repair == null ? b.Improve(input, body, volume, liquid) : b.Repair(input, body));
                if (!posted)
                    b.Issue(b.Id(repair == null ? "upgrade.unmatched" : "repair.check"),
                        input.Key + " → " + (body?.Key ?? Economy.Key(contact)));
            });
        }
    }
}
