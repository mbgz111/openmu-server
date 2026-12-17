namespace MuTrueborn.Configuration;

using System.Globalization;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence;
using MuTrueborn.MomuImport;

/// <summary>
/// Takes the spawns, gates and map settings of a MOMU catalog over into an existing OpenMU game configuration.
/// Only maps which OpenMU has already are changed, and only their permanent spawns: the spawns of invasions and
/// events stay as OpenMU configures them, and maps of events (Blood Castle, Devil Square, ...) stay as they are.
/// </summary>
public sealed class MapOverlay
{
    /// <summary>The roles of the MOMU spawn files which place monsters and NPCs all the time.</summary>
    private static readonly HashSet<string> PermanentRoles = ["NPC", "SPOT", "MONSTER"];

    private readonly IContext _context;
    private readonly GameConfiguration _configuration;
    private readonly OverlayReport _report;

    /// <summary>
    /// Initializes a new instance of the <see cref="MapOverlay"/> class.
    /// </summary>
    /// <param name="context">The context of the configuration, which creates the new spawns.</param>
    /// <param name="configuration">The game configuration which gets changed.</param>
    /// <param name="report">The report which gets the changes.</param>
    public MapOverlay(IContext context, GameConfiguration configuration, OverlayReport report)
    {
        this._context = context;
        this._configuration = configuration;
        this._report = report;
    }

    /// <summary>
    /// Applies the spawns, gates and map settings of the catalog.
    /// </summary>
    /// <param name="catalog">The catalog.</param>
    /// <returns>The task.</returns>
    public async ValueTask ApplyAsync(Catalog catalog)
    {
        var maps = this._configuration.Maps.Where(m => m.Discriminator == 0).ToDictionary(m => (int)m.Number);
        var monsters = this._configuration.Monsters.ToDictionary(m => (int)m.Number);

        foreach (var spawnsOfMap in catalog.Spawns.GroupBy(s => s.Map).OrderBy(g => g.Key))
        {
            if (!maps.TryGetValue(spawnsOfMap.Key, out var map))
            {
                this._report.Missing.Add($"Map {spawnsOfMap.Key} ({spawnsOfMap.Count()} spawns)");
                continue;
            }

            await this.ApplySpawnsAsync(map, [.. spawnsOfMap], monsters).ConfigureAwait(false);
        }

        this.ApplyGates(catalog, maps);
        this.ApplyMapSettings(catalog, maps);
    }

    /// <summary>
    /// Converts the direction of a MOMU spawn file to the one of OpenMU, which counts from 1 (0 is undefined).
    /// </summary>
    /// <param name="value">The value of the file; -1 means any direction.</param>
    /// <returns>The direction.</returns>
    internal static Direction ToDirection(int value) => value is >= 0 and <= 7 ? (Direction)(value + 1) : Direction.Undefined;

    private static int Get(Dictionary<string, string> values, string column, int defaultValue = 0)
        => values.TryGetValue(column, out var text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : defaultValue;

    private static byte Coordinate(int value) => (byte)Math.Clamp(value, 0, byte.MaxValue);

    private async ValueTask ApplySpawnsAsync(GameMapDefinition map, List<SpawnEntry> spawns, Dictionary<int, MonsterDefinition> monsters)
    {
        var name = $"Map {map.Number} {map.Name}";
        if (spawns.Any(s => !PermanentRoles.Contains(s.Role) && s.Role != "INVASION"))
        {
            this._report.Skipped.Add($"{name}: has event spawns, left as it is");
            return;
        }

        var wanted = new List<SpawnArea>();
        foreach (var spawn in spawns.Where(s => PermanentRoles.Contains(s.Role)))
        {
            if (!monsters.TryGetValue(spawn.MonsterIndex, out var monster))
            {
                this._report.Skipped.Add($"{name}: monster {spawn.MonsterIndex} isn't in OpenMU ({spawn.Role} in {spawn.SourceFile})");
                continue;
            }

            var values = spawn.Values;
            var direction = ToDirection(Get(values, "Direction", -1));
            if (spawn.Role == "SPOT")
            {
                var x1 = Get(values, "BeginPosX");
                var x2 = Get(values, "EndPosX");
                var y1 = Get(values, "BeginPosY");
                var y2 = Get(values, "EndPosY");
                wanted.Add(new SpawnArea(
                    monster,
                    Coordinate(Math.Min(x1, x2)),
                    Coordinate(Math.Max(x1, x2)),
                    Coordinate(Math.Min(y1, y2)),
                    Coordinate(Math.Max(y1, y2)),
                    (short)Math.Max(1, Get(values, "Quantity", 1)),
                    direction));
            }
            else
            {
                var x = Coordinate(Get(values, "PositionX"));
                var y = Coordinate(Get(values, "PositionY"));
                wanted.Add(new SpawnArea(monster, x, x, y, y, 1, direction));
            }
        }

        // Spawns of events and invasions stay as OpenMU configures them.
        var current = map.MonsterSpawns.Where(a => a.SpawnTrigger == SpawnTrigger.Automatic).ToList();
        var currentKeys = current.Select(a => new SpawnArea(a.MonsterDefinition!, a.X1, a.X2, a.Y1, a.Y2, a.Quantity, a.Direction).Key).Order(StringComparer.Ordinal);
        if (currentKeys.SequenceEqual(wanted.Select(a => a.Key).Order(StringComparer.Ordinal)))
        {
            return;
        }

        this._report.Changed(name, "Spawns", $"{current.Count} areas, {current.Sum(a => a.Quantity)} monsters", $"{wanted.Count} areas, {wanted.Sum(a => a.Quantity)} monsters");
        foreach (var area in current)
        {
            map.MonsterSpawns.Remove(area);
            await this._context.DeleteAsync(area).ConfigureAwait(false);
        }

        foreach (var spawn in wanted)
        {
            var area = this._context.CreateNew<MonsterSpawnArea>();
            area.GameMap = map;
            area.MonsterDefinition = spawn.Monster;
            area.SpawnTrigger = SpawnTrigger.Automatic;
            (area.X1, area.X2, area.Y1, area.Y2) = (spawn.X1, spawn.X2, spawn.Y1, spawn.Y2);
            area.Quantity = spawn.Quantity;
            area.Direction = spawn.Direction;
            map.MonsterSpawns.Add(area);
        }
    }

    private void ApplyGates(Catalog catalog, Dictionary<int, GameMapDefinition> maps)
    {
        var rows = catalog.Gates.ToDictionary(g => g.GetInt("Index", -1));
        var enterGates = maps.Values.SelectMany(m => m.EnterGates.Select(g => (Map: m, Gate: g))).ToList();
        foreach (var (map, gate) in enterGates)
        {
            if (!rows.TryGetValue(gate.Number, out var row) || row.GetInt("Flag") != 1)
            {
                this._report.Missing.Add($"Gate {gate.Number} of map {map.Number}: not an entry gate in MOMU");
                continue;
            }

            var name = $"Gate {gate.Number} ({map.Name})";
            if (row.GetInt("Map") != map.Number)
            {
                this._report.Skipped.Add($"{name}: is on map {row.GetInt("Map")} in MOMU");
                continue;
            }

            this.SetArea(name, gate, row);
            var level = (short)Math.Max(0, row.GetInt("MinLevel"));
            if (gate.LevelRequirement != level)
            {
                this._report.Changed(name, "MinLevel", gate.LevelRequirement, level);
                gate.LevelRequirement = level;
            }

            if (gate.TargetGate is { } target && rows.TryGetValue(row.GetInt("TargetGate", -1), out var targetRow) && targetRow.GetInt("Flag") == 2)
            {
                if (target.Map?.Number != targetRow.GetInt("Map"))
                {
                    this._report.Skipped.Add($"{name}: target is on map {targetRow.GetInt("Map")} in MOMU, on map {target.Map?.Number} in OpenMU");
                    continue;
                }

                this.SetArea($"{name} target", target, targetRow);
                var direction = (Direction)Math.Clamp(targetRow.GetInt("TargetDir"), 0, 8);
                if (target.Direction != direction)
                {
                    this._report.Changed($"{name} target", "Direction", target.Direction, direction);
                    target.Direction = direction;
                }
            }
        }
    }

    private void SetArea(string name, Gate gate, TableRow row)
    {
        var x1 = Coordinate(Math.Min(row.GetInt("X"), row.GetInt("TX")));
        var x2 = Coordinate(Math.Max(row.GetInt("X"), row.GetInt("TX")));
        var y1 = Coordinate(Math.Min(row.GetInt("Y"), row.GetInt("TY")));
        var y2 = Coordinate(Math.Max(row.GetInt("Y"), row.GetInt("TY")));
        if ((gate.X1, gate.Y1, gate.X2, gate.Y2) == (x1, y1, x2, y2))
        {
            return;
        }

        this._report.Changed(name, "Area", $"{gate.X1},{gate.Y1}-{gate.X2},{gate.Y2}", $"{x1},{y1}-{x2},{y2}");
        (gate.X1, gate.Y1, gate.X2, gate.Y2) = (x1, y1, x2, y2);
    }

    private void ApplyMapSettings(Catalog catalog, Dictionary<int, GameMapDefinition> maps)
    {
        foreach (var row in catalog.Maps)
        {
            if (!maps.TryGetValue(row.GetInt("Index", -1), out var map))
            {
                continue;
            }

            var multiplier = row.GetInt("ExpRate", 100) / 100.0;
            if (Math.Abs(map.ExpMultiplier - multiplier) > 0.0001)
            {
                this._report.Changed($"Map {map.Number} {map.Name}", "ExpRate", map.ExpMultiplier, multiplier);
                map.ExpMultiplier = multiplier;
            }
        }
    }

    private sealed record SpawnArea(MonsterDefinition Monster, byte X1, byte X2, byte Y1, byte Y2, short Quantity, Direction Direction)
    {
        public string Key => string.Create(CultureInfo.InvariantCulture, $"{this.Monster.Number}:{this.X1}-{this.X2}:{this.Y1}-{this.Y2}:{this.Quantity}:{(int)this.Direction}");
    }
}
