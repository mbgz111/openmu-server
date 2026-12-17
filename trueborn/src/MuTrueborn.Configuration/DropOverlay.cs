namespace MuTrueborn.Configuration;

using System.Globalization;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.Persistence;
using MuTrueborn.MomuImport;

/// <summary>
/// Takes the drop rules of MOMU (<c>Item\ItemDrop.xml</c>) over into the drop item groups of the maps of OpenMU.
/// </summary>
/// <remarks>
/// MOMU rolls every row of a rule on its own; OpenMU rolls once over all groups of a kill. With small chances,
/// one group per row gives about the same rates. Where the rows of a map add up to more than 100%, OpenMU drops
/// less than MOMU: such maps are listed in the report.
/// A map with its own MOMU rule loses the random, excellent and jewel groups of OpenMU, because MOMU replaces the
/// ordinary equipment drop there too. The money group stays.
/// </remarks>
public sealed class DropOverlay
{
    /// <summary>The prefix of the description of the groups which are made from MOMU rules.</summary>
    internal const string DescriptionPrefix = "MOMU ";

    private static readonly SpecialItemType[] ReplacedTypes = [SpecialItemType.RandomItem, SpecialItemType.Excellent, SpecialItemType.Jewel];

    private readonly IContext _context;
    private readonly GameConfiguration _configuration;
    private readonly OverlayReport _report;

    /// <summary>
    /// Initializes a new instance of the <see cref="DropOverlay"/> class.
    /// </summary>
    /// <param name="context">The context of the configuration, which creates the new groups.</param>
    /// <param name="configuration">The game configuration which gets changed.</param>
    /// <param name="report">The report which gets the changes.</param>
    public DropOverlay(IContext context, GameConfiguration configuration, OverlayReport report)
    {
        this._context = context;
        this._configuration = configuration;
        this._report = report;
    }

    /// <summary>
    /// Applies the drop rules of the catalog.
    /// </summary>
    /// <param name="catalog">The catalog.</param>
    /// <returns>The task.</returns>
    public async ValueTask ApplyAsync(Catalog catalog)
    {
        var maps = this._configuration.Maps.Where(m => m.Discriminator == 0).ToDictionary(m => (int)m.Number);
        var items = this._configuration.Items.ToDictionary(i => ((int)i.Group, (int)i.Number));
        var monsters = this._configuration.Monsters.ToDictionary(m => (int)m.Number);
        var itemDropRates = catalog.Maps.ToDictionary(m => m.GetInt("Index", -1), m => m.GetInt("ItemDrop", 100));

        var wanted = maps.Keys.ToDictionary(n => n, _ => new List<Group>());
        var mapsWithOwnRules = new HashSet<int>();
        foreach (var rule in catalog.DropRules)
        {
            var mapNumber = Get(rule.Values, "MapNumber", -1);
            if (mapNumber >= 0 && !maps.ContainsKey(mapNumber))
            {
                if (rule.Items.Count > 0)
                {
                    this._report.Missing.Add($"Drop rule of map {mapNumber} ({rule.Items.Count} items)");
                }

                continue;
            }

            if (mapNumber >= 0 && rule.Items.Count > 0)
            {
                mapsWithOwnRules.Add(mapNumber);
            }

            var applyMapRate = Get(rule.Values, "ApplyMapRate") == 1;
            foreach (var row in rule.Items)
            {
                var key = (Get(row, "Cat"), Get(row, "Index"));
                if (!items.TryGetValue(key, out var item))
                {
                    this._report.Skipped.Add($"Drop rule of map {mapNumber}: item {key.Item1}:{key.Item2} isn't in OpenMU");
                    continue;
                }

                var monsterIndex = Get(row, "MonsterIndex", -1);
                MonsterDefinition? monster = null;
                if (monsterIndex >= 0 && !monsters.TryGetValue(monsterIndex, out monster))
                {
                    this._report.Skipped.Add($"Drop rule of map {mapNumber}: monster {monsterIndex} isn't in OpenMU");
                    continue;
                }

                foreach (var target in mapNumber >= 0 ? [mapNumber] : maps.Keys.ToArray())
                {
                    var rate = Get(row, "DropRate") / 1_000_000.0;
                    if (applyMapRate)
                    {
                        rate *= itemDropRates.GetValueOrDefault(target, 100) / 100.0;
                    }

                    wanted[target].Add(new Group(
                        item,
                        monster,
                        rate,
                        (byte)Math.Clamp(Get(row, "Level"), 0, 15),
                        Level(Get(row, "MonsterMinLevel", -1)),
                        Level(Get(row, "MonsterMaxLevel", -1)),
                        Get(row, "ExcOption", -1) > 0 ? SpecialItemType.Excellent : Get(row, "SetOption", -1) > 0 ? SpecialItemType.Ancient : SpecialItemType.None));
                }
            }
        }

        foreach (var (number, groups) in wanted.OrderBy(w => w.Key))
        {
            await this.ApplyMapAsync(maps[number], groups, mapsWithOwnRules.Contains(number)).ConfigureAwait(false);
        }
    }

    private static int Get(Dictionary<string, string> values, string column, int defaultValue = 0)
        => values.TryGetValue(column, out var text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : defaultValue;

    private static byte? Level(int value) => value < 0 ? null : (byte)Math.Min(value, byte.MaxValue);

    private static bool IsFromMomu(DropItemGroup group)
        => ((string?)group.Description)?.StartsWith(DescriptionPrefix, StringComparison.Ordinal) is true;

    private static string Key(DropItemGroup group)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"{group.PossibleItems.FirstOrDefault()?.Group}:{group.PossibleItems.FirstOrDefault()?.Number}:{group.Monster?.Number}:{group.Chance:R}:{group.ItemLevel}:{group.MinimumMonsterLevel}:{group.MaximumMonsterLevel}:{group.ItemType}");

    private async ValueTask ApplyMapAsync(GameMapDefinition map, List<Group> groups, bool hasOwnRules)
    {
        var name = $"Map {map.Number} {map.Name}";
        var current = map.DropItemGroups.Where(IsFromMomu).ToList();
        var replaced = hasOwnRules ? map.DropItemGroups.Where(g => !IsFromMomu(g) && ReplacedTypes.Contains(g.ItemType)).ToList() : [];
        var currentKeys = current.Select(Key).Order(StringComparer.Ordinal);
        if (replaced.Count == 0 && currentKeys.SequenceEqual(groups.Select(g => g.Key).Order(StringComparer.Ordinal)))
        {
            return;
        }

        this._report.Changed(name, "Drop groups", $"{current.Count} MOMU, {replaced.Count} OpenMU random/excellent/jewel", $"{groups.Count} MOMU");
        foreach (var group in replaced)
        {
            // The groups of OpenMU are shared by the maps, so they are only taken off the map.
            map.DropItemGroups.Remove(group);
        }

        foreach (var group in current)
        {
            map.DropItemGroups.Remove(group);
            this._configuration.DropItemGroups.Remove(group);
            await this._context.DeleteAsync(group).ConfigureAwait(false);
        }

        foreach (var wanted in groups)
        {
            var group = this._context.CreateNew<DropItemGroup>();
            group.Description = $"{DescriptionPrefix}{map.Number}: {wanted.Item.Name}";
            group.Chance = wanted.Chance;
            group.ItemLevel = wanted.ItemLevel;
            group.MinimumMonsterLevel = wanted.MinimumMonsterLevel;
            group.MaximumMonsterLevel = wanted.MaximumMonsterLevel;
            group.Monster = wanted.Monster;
            group.ItemType = wanted.ItemType;
            group.PossibleItems.Add(wanted.Item);
            this._configuration.DropItemGroups.Add(group);
            map.DropItemGroups.Add(group);
        }

        var total = groups.Where(g => g.Monster is null).Sum(g => g.Chance);
        if (total > 1.0)
        {
            this._report.Skipped.Add($"{name}: the drop rates add up to {total:P0}, OpenMU drops at most one item per roll, so fewer items drop than in MOMU");
        }
    }

    private sealed record Group(ItemDefinition Item, MonsterDefinition? Monster, double Chance, byte ItemLevel, byte? MinimumMonsterLevel, byte? MaximumMonsterLevel, SpecialItemType ItemType)
    {
        public string Key => string.Create(
            CultureInfo.InvariantCulture,
            $"{this.Item.Group}:{this.Item.Number}:{this.Monster?.Number}:{this.Chance:R}:{this.ItemLevel}:{this.MinimumMonsterLevel}:{this.MaximumMonsterLevel}:{this.ItemType}");
    }
}
