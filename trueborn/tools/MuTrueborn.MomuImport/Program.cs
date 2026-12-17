using System.Text.Encodings.Web;
using System.Text.Json;
using MuTrueborn.MomuImport;

const string usage = """
    momu-import <MOMU Data folder> <output catalog.json> [--new-items 0|1]

    Reads the configuration of a MOMU server (e.g. "...\4.MuServer\Sub-1\Data") and writes
    a neutral JSON catalog of items, monsters, spawns, gates, map settings and drop rules.
    Nothing in the MOMU folder is changed.

    --new-items  1 (default) uses the Season 20 item lines, like NewItemsEnable = 1;
                 0 uses the Classic (Season 6) lines.
    """;

if (args.Length < 2)
{
    Console.Error.WriteLine(usage);
    return 1;
}

var newItems = true;
for (var i = 2; i < args.Length; i++)
{
    if (args[i] == "--new-items" && i + 1 < args.Length)
    {
        newItems = args[++i] != "0";
    }
    else
    {
        Console.Error.WriteLine($"Unknown argument: {args[i]}");
        Console.Error.WriteLine(usage);
        return 1;
    }
}

Catalog catalog;
try
{
    catalog = MomuDataLoader.Load(args[0], newItems);
}
catch (Exception ex) when (ex is DirectoryNotFoundException or System.Xml.XmlException or IOException)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}

var options = new JsonSerializerOptions
{
    WriteIndented = true,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
};
await using (var output = File.Create(args[1]))
{
    await JsonSerializer.SerializeAsync(output, catalog, options).ConfigureAwait(false);
}

Console.WriteLine($"Profile:      {catalog.Profile ?? "(none)"}");
Console.WriteLine($"Item lines:   {(catalog.NewItemsEnabled ? "Season 20" : "Classic")}");
Console.WriteLine($"Items:        {catalog.Items.Count} in {catalog.Items.Select(i => i.Group).Distinct().Count()} groups");
Console.WriteLine($"Monsters:     {catalog.Monsters.Count}");
Console.WriteLine($"Spawns:       {catalog.Spawns.Count} on {catalog.Spawns.Select(s => s.Map).Distinct().Count()} maps");
Console.WriteLine($"Gates:        {catalog.Gates.Count}");
Console.WriteLine($"Map settings: {catalog.Maps.Count}");
Console.WriteLine($"Drop rules:   {catalog.DropRules.Count} with {catalog.DropRules.Sum(r => r.Items.Count)} items");
Console.WriteLine($"Warnings:     {catalog.Warnings.Count}");
foreach (var warning in catalog.Warnings.Take(20))
{
    Console.WriteLine($"  {warning}");
}

if (catalog.Warnings.Count > 20)
{
    Console.WriteLine($"  ... {catalog.Warnings.Count - 20} more in the catalog file");
}

return 0;
