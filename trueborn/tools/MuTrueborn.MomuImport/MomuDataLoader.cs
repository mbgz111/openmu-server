namespace MuTrueborn.MomuImport;

using System.Text;
using System.Xml.Linq;
using MuTrueborn.MomuImport.Parsing;

/// <summary>
/// Loads a MOMU <c>Data</c> folder (e.g. <c>4.MuServer\Sub-1\Data</c>) into a <see cref="Catalog"/>.
/// The active movement profile (<c>Move\Profile.txt</c>, e.g. 621) adds its own monsters,
/// spawns, gates and map settings on top of the base files, like the MOMU GameServer does.
/// </summary>
public static class MomuDataLoader
{
    /// <summary>The columns of Gate.txt (the profile copies have no header line).</summary>
    private static readonly IReadOnlyList<string> GateColumns =
        ["Index", "Flag", "Map", "X", "Y", "TX", "TY", "TargetGate", "TargetDir", "MinLevel", "MaxLevel", "MinReset", "MaxReset", "AccountLevel"];

    /// <summary>The columns of MapManager.txt (the profile copies have no header line).</summary>
    private static readonly IReadOnlyList<string> MapManagerColumns =
        ["Index", "NonPK", "ViewRange", "ExpRate", "ItemDrop", "ExcDrop", "SetDrop", "SockDrop", "Helper", "Gens", "CustAtt", "CustStore", "CustPick", "PkDrop", "Trade", "DeathGate", "Comment"];

    /// <summary>Loads the folder.</summary>
    /// <param name="dataFolder">The MOMU <c>Data</c> folder.</param>
    /// <param name="newItemsEnabled">The MOMU setting <c>NewItemsEnable</c>: true uses the Season 20 item lines.</param>
    public static Catalog Load(string dataFolder, bool newItemsEnabled)
    {
        if (!Directory.Exists(dataFolder))
        {
            throw new DirectoryNotFoundException($"MOMU data folder not found: {dataFolder}");
        }

        var catalog = new Catalog { NewItemsEnabled = newItemsEnabled };
        var warnings = catalog.Warnings;

        var profileFile = Path.Combine(dataFolder, "Move", "Profile.txt");
        catalog.Profile = File.Exists(profileFile) ? File.ReadAllText(profileFile).Trim() : null;
        var profileFolder = catalog.Profile is { Length: > 0 } profile ? Path.Combine(dataFolder, "Move", "Profiles", profile) : null;
        if (profileFolder is not null && !Directory.Exists(profileFolder))
        {
            warnings.Add($"profile folder {profileFolder} not found, only the base files are read");
            profileFolder = null;
        }

        var itemFile = Path.Combine(dataFolder, "Item", "Item.xml");
        if (File.Exists(itemFile))
        {
            catalog.Items.AddRange(ItemXmlParser.Parse(XDocument.Load(itemFile), newItemsEnabled, warnings));
        }
        else
        {
            warnings.Add("Item\\Item.xml not found");
        }

        LoadMonsters(catalog, Path.Combine(dataFolder, "Monster"), dataFolder);
        if (profileFolder is not null)
        {
            LoadMonsters(catalog, profileFolder, dataFolder);
        }

        LoadSpawns(catalog, Path.Combine(dataFolder, "Monster", "MonsterSetBase"), dataFolder);
        if (profileFolder is not null)
        {
            LoadSpawns(catalog, Path.Combine(profileFolder, "MonsterSetBase"), dataFolder);
        }

        // A profile file replaces the base file of the same name.
        catalog.Gates.AddRange(ReadTable(FirstExisting(profileFolder, Path.Combine(dataFolder, "Move"), "Gate.txt"), GateColumns, dataFolder, warnings));
        catalog.Maps.AddRange(ReadTable(FirstExisting(profileFolder, dataFolder, "MapManager.txt"), MapManagerColumns, dataFolder, warnings));

        var dropFile = Path.Combine(dataFolder, "Item", "ItemDrop.xml");
        if (File.Exists(dropFile))
        {
            catalog.DropRules.AddRange(ItemDropParser.Parse(XDocument.Load(dropFile)));
        }

        CheckReferences(catalog);
        return catalog;
    }

    private static void LoadMonsters(Catalog catalog, string folder, string dataFolder)
    {
        // The GameServer prefers Monster.xml over Monster.txt in the same folder.
        var xml = Path.Combine(folder, "Monster.xml");
        var text = Path.Combine(folder, "Monster.txt");
        List<MonsterEntry> monsters;
        if (File.Exists(xml))
        {
            monsters = MonsterParser.ParseXml(XDocument.Load(xml), Relative(dataFolder, xml), catalog.Warnings);
        }
        else if (File.Exists(text))
        {
            monsters = MonsterParser.ParseText(ReadLines(text), Relative(dataFolder, text), catalog.Warnings);
        }
        else
        {
            return;
        }

        foreach (var monster in monsters)
        {
            var existing = catalog.Monsters.FindIndex(m => m.Index == monster.Index);
            if (existing >= 0)
            {
                catalog.Monsters[existing] = monster;
            }
            else
            {
                catalog.Monsters.Add(monster);
            }
        }
    }

    private static void LoadSpawns(Catalog catalog, string folder, string dataFolder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*.xml").Order(StringComparer.OrdinalIgnoreCase))
        {
            catalog.Spawns.AddRange(SpawnParser.Parse(XDocument.Load(file), Relative(dataFolder, file), catalog.Warnings));
        }
    }

    private static List<TableRow> ReadTable(string? file, IReadOnlyList<string> columns, string dataFolder, List<string> warnings)
        => file is null ? [] : TextTable.Read(ReadLines(file), columns, warnings, Relative(dataFolder, file));

    private static string? FirstExisting(string? profileFolder, string baseFolder, string fileName)
    {
        if (profileFolder is not null && File.Exists(Path.Combine(profileFolder, fileName)))
        {
            return Path.Combine(profileFolder, fileName);
        }

        var basePath = Path.Combine(baseFolder, fileName);
        return File.Exists(basePath) ? basePath : null;
    }

    private static void CheckReferences(Catalog catalog)
    {
        var known = catalog.Monsters.Select(m => m.Index).ToHashSet();
        foreach (var missing in catalog.Spawns.Where(s => !known.Contains(s.MonsterIndex)).GroupBy(s => s.MonsterIndex))
        {
            catalog.Warnings.Add($"monster {missing.Key} is spawned {missing.Count()} times but not defined (first in {missing.First().SourceFile})");
        }
    }

    private static IEnumerable<string> ReadLines(string file)
    {
        // The text tables are ANSI; Latin-1 keeps every byte without failing.
        return File.ReadLines(file, Encoding.Latin1);
    }

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path);
}
