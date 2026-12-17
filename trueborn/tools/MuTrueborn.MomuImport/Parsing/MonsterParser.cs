namespace MuTrueborn.MomuImport.Parsing;

using System.Xml.Linq;

/// <summary>
/// Reads the monster definitions: <c>Monster.txt</c> (a table without usable header names)
/// and <c>Monster.xml</c> (named attributes, preferred by the GameServer when present).
/// </summary>
internal static class MonsterParser
{
    /// <summary>The columns of Monster.txt, named like the attributes of Monster.xml.</summary>
    public static readonly IReadOnlyList<string> Columns =
    [
        "Index", "Rate", "Name", "Level", "MaxLife", "MaxMana", "DamageMin", "DamageMax", "Defense", "MagicDefense",
        "AttackRate", "DefenseRate", "MoveRange", "AttackType", "AttackRange", "ViewRange", "MoveSpeed", "AttackSpeed",
        "RegenTime", "Attribute", "ItemRate", "MoneyRate", "MaxItemLevel", "MonsterSkill",
        "Resistance1", "Resistance2", "Resistance3", "Resistance4",
    ];

    /// <summary>Reads a Monster.txt.</summary>
    public static List<MonsterEntry> ParseText(IEnumerable<string> lines, string fileName, List<string> warnings)
        => TextTable.Read(lines, Columns, warnings, fileName).Select(row => ToEntry(row.Values, fileName, warnings)).OfType<MonsterEntry>().ToList();

    /// <summary>Reads a Monster.xml.</summary>
    public static List<MonsterEntry> ParseXml(XDocument document, string fileName, List<string> warnings)
        => document.Descendants("Monster")
            .Select(e => e.Attributes().ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.OrdinalIgnoreCase))
            .Select(values => ToEntry(values, fileName, warnings))
            .OfType<MonsterEntry>()
            .ToList();

    private static MonsterEntry? ToEntry(Dictionary<string, string> values, string fileName, List<string> warnings)
    {
        if (!values.TryGetValue("Index", out var indexText) || !int.TryParse(indexText, out var index))
        {
            warnings.Add($"{fileName}: monster without a numeric Index, skipped");
            return null;
        }

        var entry = new MonsterEntry
        {
            Index = index,
            Name = values.TryGetValue("Name", out var name) ? name.Trim() : string.Empty,
            SourceFile = fileName,
        };

        foreach (var (key, value) in values)
        {
            entry.Values[key] = key == "Name" ? value.Trim() : value;
        }

        return entry;
    }
}
