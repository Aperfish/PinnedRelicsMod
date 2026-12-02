using System;
using System.Linq;
using PinnedRelicsMod;

internal static class Program
{
    private static int _checks;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        _checks++;
    }

    private static void Main()
    {
        string[] unknown;
        var defaults = RelicCatalog.Select(RelicCatalog.DefaultNames, out unknown);
        Check(unknown.Length == 0 && defaults.Select(r => r.Id).SequenceEqual(new[] {50024,50082,50041,50086,50078,50079,50010,50011}), "Default eight relics or order changed");
        var extended = RelicCatalog.Select(RelicCatalog.DefaultNames + ",星币锤", out unknown);
        Check(unknown.Length == 0 && extended.Length == 9 && extended[8].Id == 50043, "Chinese-name addition failed");
        var separated = RelicCatalog.Select(" 磨刀石，友情微章；肾上腺素－高效\n紫色飞星、金色飞星|星币锤", out unknown);
        Check(unknown.Length == 0 && separated.Length == 6 && separated[0].Id == 50082 && separated[2].Id == 50024, "Separators or name normalization failed");
        var duplicate = RelicCatalog.Select("磨刀石,星币锤,磨刀石,友情徽章,友情微章", out unknown);
        Check(duplicate.Select(r => r.Id).SequenceEqual(new[] {50082,50043,50041}), "Duplicate aliases or ordering failed");
        var misspelled = RelicCatalog.Select("飞星,不正确的名称,磨刀石,不正确的名称", out unknown);
        Check(misspelled.Length == 1 && unknown.SequenceEqual(new[] {"飞星", "不正确的名称"}), "Unknown names are not diagnosed accurately");
        Check(RelicCatalog.Select(" \r\n，、;", out unknown).Length == 0 && unknown.Length == 0, "Empty list does not clear selection");
        string allNames = string.Join(",", RelicCatalogData.Create().Select(r => r.Name));
        var all = RelicCatalog.Select(allNames, out unknown);
        Check(all.Length == 90 && unknown.Length == 0, "Offline catalogue incomplete or contains duplicate names");
        var brokenWatch = RelicCatalog.Select("时间怀表（破碎）", out unknown);
        Check(unknown.Length == 0 && brokenWatch.Length == 1 && brokenWatch[0].Id == 50080, "Game-native broken-watch name missing");
        var visible = new bool[all.Length];
        var owned = all.Where((_, i) => i >= 32).Select(r => r.Id).ToArray();
        int count = RelicCatalog.FillOwned(all, owned, visible);
        Check(count == all.Length - 32 && !visible.Take(32).Any(v => v) && visible.Skip(32).All(v => v), "Selections beyond 32 entries are lost");
        Check(RelicCatalog.FillOwned(all, null, visible) == 0 && !visible.Any(v => v), "Removed inventory leaves stale icons");
        float scale = RelicCatalog.FitScale(12, 30, 3, 180);
        Check(scale > 0 && (12 * 30 + 11 * 3) * scale <= 180.001f, "Configured row overflows its available width");
        var hp = RelicState.Unknown; hp.Hp = 10; hp.MaxHp = 10;
        Check(RelicConditions.IsActive(RelicConditions.KnifeBasic, hp) && RelicConditions.IsActive(RelicConditions.KnifeSharp, hp)
            && !RelicConditions.IsActive(RelicConditions.Adrenaline, hp) && !RelicConditions.IsActive(RelicConditions.Whetstone, hp), "Full HP conditions wrong");
        hp.Hp = 5;
        Check(!RelicConditions.IsActive(RelicConditions.KnifeBasic, hp) && RelicConditions.IsActive(RelicConditions.Adrenaline, hp)
            && RelicConditions.IsActive(RelicConditions.Whetstone, hp), "Exactly 50% HP must count as \"不超过50%\"");
        hp.Hp = 6; hp.MaxHp = 11;
        Check(!RelicConditions.IsActive(RelicConditions.Adrenaline, hp), "Above half HP (odd max) must be inactive");
        hp.Hp = 0;
        Check(!RelicConditions.IsActive(RelicConditions.Adrenaline, hp) && !RelicConditions.IsActive(RelicConditions.KnifeBasic, hp), "Knocked-out player shows active relics");
        var counters = RelicState.Unknown; counters.Gold = 20; counters.Energy = 5; counters.Salary = 3; counters.Crime = 0;
        Check(!RelicConditions.IsActive(RelicConditions.CoinHammer, counters) && !RelicConditions.IsActive(RelicConditions.Airbag, counters)
            && RelicConditions.IsActive(RelicConditions.ElectricCore, counters) && !RelicConditions.IsActive(RelicConditions.Flashlight, counters)
            && !RelicConditions.IsActive(RelicConditions.Magnifier, counters) && !RelicConditions.IsActive(RelicConditions.EnergyRecycle, counters), "Counter thresholds below limit wrong");
        counters.Gold = 21; counters.Energy = 6; counters.Salary = 4; counters.Crime = 1;
        Check(RelicConditions.IsActive(RelicConditions.CoinHammer, counters) && RelicConditions.IsActive(RelicConditions.Airbag, counters)
            && RelicConditions.IsActive(RelicConditions.EnergyRecycle, counters) && !RelicConditions.IsActive(RelicConditions.ElectricSword, counters)
            && RelicConditions.IsActive(RelicConditions.Flashlight, counters) && RelicConditions.IsActive(RelicConditions.Magnifier, counters), "Counter thresholds at limit wrong");
        Check(defaults.All(r => RelicConditions.IsActive(r.Id, RelicState.Unknown)) && !RelicConditions.IsActive(RelicConditions.BrokenWatch, RelicState.Unknown),
            "Unreadable state must never grey a relic (except the broken watch)");
        Check(all.Where(r => !RelicConditions.IsConditional(r.Id)).All(r => RelicConditions.IsActive(r.Id, counters))
            && all.Count(r => RelicConditions.IsConditional(r.Id)) == 13, "Unconditional relics must stay active / conditional ids not in catalogue");
        Console.WriteLine(_checks + " checks passed: default appearance list, Chinese addition, ordering, separators, unknown names, empty config, 90 relics, >32 entries, inventory removal, row fit, relic conditions.");
    }
}
