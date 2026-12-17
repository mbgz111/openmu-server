namespace MuTrueborn.MomuImport;

/// <summary>
/// The neutral catalog which is produced from a MOMU <c>Data</c> folder.
/// It keeps the MOMU numbering (item group/number, monster index, map number),
/// so that a later migration of the MOMU database can map every stored value.
/// Every entry also keeps its raw attributes, so that nothing of the source is lost.
/// </summary>
public sealed class Catalog
{
    /// <summary>Gets or sets the movement profile which was applied (e.g. 621).</summary>
    public string? Profile { get; set; }

    /// <summary>Gets or sets a value indicating whether the Season 20 item lines were used (MOMU <c>NewItemsEnable</c>).</summary>
    public bool NewItemsEnabled { get; set; }

    /// <summary>Gets the item definitions.</summary>
    public List<ItemEntry> Items { get; } = [];

    /// <summary>Gets the monster and NPC definitions.</summary>
    public List<MonsterEntry> Monsters { get; } = [];

    /// <summary>Gets the spawns of monsters and NPCs.</summary>
    public List<SpawnEntry> Spawns { get; } = [];

    /// <summary>Gets the gates (warp entries and exits).</summary>
    public List<TableRow> Gates { get; } = [];

    /// <summary>Gets the per-map settings of the map manager.</summary>
    public List<TableRow> Maps { get; } = [];

    /// <summary>Gets the explicit drop rules.</summary>
    public List<DropRule> DropRules { get; } = [];

    /// <summary>Gets the problems found while reading, which need a look.</summary>
    public List<string> Warnings { get; } = [];
}

/// <summary>One row of a whitespace separated MOMU table, keyed by the column names of its header.</summary>
/// <param name="Values">The values by column name.</param>
public sealed record TableRow(Dictionary<string, string> Values)
{
    /// <summary>Gets an integer value, or the default when the column is missing or not a number.</summary>
    public int GetInt(string column, int defaultValue = 0)
        => this.Values.TryGetValue(column, out var value) && int.TryParse(value, out var result) ? result : defaultValue;
}

/// <summary>An item definition.</summary>
public sealed class ItemEntry
{
    /// <summary>Gets or sets the group (MOMU section index).</summary>
    public int Group { get; set; }

    /// <summary>Gets or sets the number inside the group.</summary>
    public int Number { get; set; }

    /// <summary>Gets or sets the original Webzen number, when MOMU moved the item (pentagrams 12:200+ to 15:100+).</summary>
    public int? WebzenNumber { get; set; }

    /// <summary>Gets or sets the name used by the server.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets which line the effective values come from: <c>Season20</c> or <c>Classic</c>.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>Gets the effective values after applying the MOMU rules for the two lines.</summary>
    public Dictionary<string, string> Values { get; } = [];

    /// <summary>Gets the usable classes with their minimum class stage (1 = any, 2..4 = 2nd..4th class).</summary>
    public Dictionary<string, int> Classes { get; } = [];

    /// <summary>Gets the raw Season 20 line, when present.</summary>
    public Dictionary<string, string>? Season20Line { get; set; }

    /// <summary>Gets the raw Classic (Season 6) line, when present.</summary>
    public Dictionary<string, string>? ClassicLine { get; set; }
}

/// <summary>A monster or NPC definition.</summary>
public sealed class MonsterEntry
{
    /// <summary>Gets or sets the monster index (the MOMU class number).</summary>
    public int Index { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the file the definition comes from.</summary>
    public string SourceFile { get; set; } = string.Empty;

    /// <summary>Gets the values by the Monster.xml attribute names.</summary>
    public Dictionary<string, string> Values { get; } = [];
}

/// <summary>A spawn of a monster or NPC on a map.</summary>
public sealed class SpawnEntry
{
    /// <summary>Gets or sets the map number.</summary>
    public int Map { get; set; }

    /// <summary>Gets or sets the role of the spawn, the element it is listed under (NPC, SPOT, INVASION, ...).</summary>
    public string Role { get; set; } = string.Empty;

    /// <summary>Gets or sets the monster index.</summary>
    public int MonsterIndex { get; set; }

    /// <summary>Gets or sets the file the spawn comes from.</summary>
    public string SourceFile { get; set; } = string.Empty;

    /// <summary>Gets the raw attributes of the spawn (positions, range, quantity, direction, element, ...).</summary>
    public Dictionary<string, string> Values { get; } = [];
}

/// <summary>An explicit drop rule of ItemDrop.xml.</summary>
public sealed class DropRule
{
    /// <summary>Gets the attributes of the rule (MapNumber, ApplyMapRate, ContinueDefault).</summary>
    public Dictionary<string, string> Values { get; } = [];

    /// <summary>Gets the items of the rule with their attributes (Cat, Index, DropRate per 1,000,000, ...).</summary>
    public List<Dictionary<string, string>> Items { get; } = [];
}
