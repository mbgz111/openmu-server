namespace MuTrueborn.MomuImport.Parsing;

using System.Globalization;
using System.Xml.Linq;

/// <summary>
/// Reads the per-map spawn files of the <c>MonsterSetBase</c> folders, e.g. <c>000 - Lorencia.xml</c>
/// or the additional <c>000 - Lorencia~MOMU Roaming.xml</c>. The first three digits of the file name
/// are the map number; every child element of the root is a role (NPC, SPOT, INVASION, ...) whose
/// <c>Config</c> elements are the spawns.
/// </summary>
internal static class SpawnParser
{
    /// <summary>Gets the map number from the file name, or null when it does not start with one.</summary>
    public static int? MapFromFileName(string fileName)
    {
        var name = Path.GetFileName(fileName);
        return name.Length >= 3 && int.TryParse(name.AsSpan(0, 3), NumberStyles.None, CultureInfo.InvariantCulture, out var map) ? map : null;
    }

    /// <summary>Reads one spawn file.</summary>
    public static List<SpawnEntry> Parse(XDocument document, string fileName, List<string> warnings)
    {
        var result = new List<SpawnEntry>();
        if (MapFromFileName(fileName) is not { } map)
        {
            warnings.Add($"{fileName}: no map number at the start of the file name, skipped");
            return result;
        }

        foreach (var role in document.Root?.Elements() ?? [])
        {
            foreach (var config in role.Elements("Config"))
            {
                var values = config.Attributes().ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.OrdinalIgnoreCase);
                if (!values.TryGetValue("Class", out var classText) || !int.TryParse(classText, out var monster))
                {
                    warnings.Add($"{fileName}: {role.Name.LocalName} entry without a numeric Class, skipped");
                    continue;
                }

                var spawn = new SpawnEntry
                {
                    Map = map,
                    Role = role.Name.LocalName,
                    MonsterIndex = monster,
                    SourceFile = fileName,
                };

                foreach (var (key, value) in values)
                {
                    spawn.Values[key] = value;
                }

                result.Add(spawn);
            }
        }

        return result;
    }
}
