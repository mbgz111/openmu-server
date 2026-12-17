namespace MuTrueborn.MomuImport.Parsing;

using System.Xml.Linq;

/// <summary>
/// Reads <c>Data\Item\Item.xml</c>: one <c>&lt;Item&gt;</c> line (Season 20) and an optional
/// <c>&lt;Classic&gt;</c> line (Season 6) per item, as described in the header comment of the file.
/// </summary>
internal static class ItemXmlParser
{
    /// <summary>The class columns of the file, in the order of the file.</summary>
    public static readonly IReadOnlyList<string> ClassColumns =
        ["DW", "DK", "FE", "MG", "DL", "SU", "RF", "GL", "RW", "SL", "GC", "KM", "LM", "IK", "AL", "CR"];

    /// <summary>
    /// The items which the MOMU GameServer always loads with their Season 20 line,
    /// also when <c>NewItemsEnable</c> is 0 (listed in the header of Item.xml).
    /// </summary>
    private static readonly (int Group, int From, int To)[] AlwaysLoaded =
    [
        (15, 100, 152), // pentagram system
        (13, 506, 508), // giant mounts
        (15, 160, 171), // artifact system
        (13, 192, 198), // guardian system
        (14, 292, 292), // season pass
        (14, 294, 295), // season pass
    ];

    /// <summary>Reads all items.</summary>
    /// <param name="document">The loaded Item.xml.</param>
    /// <param name="newItemsEnabled">The MOMU setting <c>[DevMode] NewItemsEnable</c>.</param>
    /// <param name="warnings">Receives the problems.</param>
    public static List<ItemEntry> Parse(XDocument document, bool newItemsEnabled, List<string> warnings)
    {
        var result = new List<ItemEntry>();
        foreach (var section in document.Descendants("Section"))
        {
            if (!int.TryParse((string?)section.Attribute("Index"), out var group))
            {
                warnings.Add("Item.xml: section without a numeric Index, skipped");
                continue;
            }

            foreach (var item in section.Elements("Item"))
            {
                if (ParseItem(group, item, newItemsEnabled, warnings) is { } entry)
                {
                    result.Add(entry);
                }
            }
        }

        return result;
    }

    private static ItemEntry? ParseItem(int group, XElement item, bool newItemsEnabled, List<string> warnings)
    {
        if (!int.TryParse((string?)item.Attribute("Index"), out var number))
        {
            warnings.Add($"Item.xml: item without a numeric Index in group {group}, skipped");
            return null;
        }

        var season20 = Attributes(item);
        season20.Remove("Index");
        var hasSeason20Values = season20.Count > 0;
        var classicElement = item.Element("Classic");
        var classic = classicElement is null ? null : Attributes(classicElement);

        var entry = new ItemEntry
        {
            Group = group,
            Number = number,
            Season20Line = hasSeason20Values ? season20 : null,
            ClassicLine = classic,
        };

        if (season20.TryGetValue("WebzenIndex", out var webzen) && int.TryParse(webzen, out var webzenNumber))
        {
            entry.WebzenNumber = webzenNumber;
        }

        var useSeason20 = hasSeason20Values && (newItemsEnabled || IsAlwaysLoaded(group, number));
        if (!useSeason20 && classic is null)
        {
            // Exists only with NewItemsEnable = 1.
            return null;
        }

        if (useSeason20)
        {
            entry.Source = "Season20";
            foreach (var (key, value) in season20)
            {
                entry.Values[key] = value;
            }

            if (classic is not null)
            {
                // MOMU rules: Slot -1 keeps the Classic slot, Drop always comes from the Classic line.
                if (entry.Values.TryGetValue("Slot", out var slot) && slot == "-1" && classic.TryGetValue("Slot", out var classicSlot))
                {
                    entry.Values["Slot"] = classicSlot;
                }

                if (classic.TryGetValue("Drop", out var classicDrop))
                {
                    entry.Values["Drop"] = classicDrop;
                }
            }
        }
        else
        {
            entry.Source = "Classic";
            foreach (var (key, value) in classic!)
            {
                entry.Values[key] = value;
            }
        }

        entry.Name = entry.Values.TryGetValue("Name", out var name) ? name : string.Empty;
        foreach (var column in ClassColumns)
        {
            if (entry.Values.TryGetValue(column, out var stage) && int.TryParse(stage, out var stageValue) && stageValue > 0)
            {
                entry.Classes[column] = stageValue;
            }
        }

        return entry;
    }

    private static bool IsAlwaysLoaded(int group, int number)
        => AlwaysLoaded.Any(range => range.Group == group && number >= range.From && number <= range.To);

    private static Dictionary<string, string> Attributes(XElement element)
        => element.Attributes().ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.OrdinalIgnoreCase);
}
