using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.EntityFramework;
using MUnique.OpenMU.Persistence.EntityFramework.Json;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;
using MuTrueborn.Configuration;
using Season6 = MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.DataInitialization;

const string usage = """
    momu-apply <catalog.json> <report.md> [--database]

    Takes the equipment (item groups 0-11), the monsters, the spawns, gates and map settings of
    a MOMU catalog over into the game configuration of OpenMU and writes what changed into the report.

    Without --database it's a dry run: the Season 6 configuration of OpenMU is created in
    memory, changed there and thrown away. Nothing is saved.

    With --database the configuration in the database of ConnectionSettings.xml (or DB_HOST,
    DB_ADMIN_USER, DB_ADMIN_PW) is changed and saved. Make a backup before, and restart the
    servers afterwards.
    """;

if (args.Length is < 2 or > 3 || (args.Length == 3 && args[2] != "--database"))
{
    Console.Error.WriteLine(usage);
    return 1;
}

var catalog = await CatalogFile.ReadAsync(args[0]).ConfigureAwait(false);
var useDatabase = args.Length == 3;

IPersistenceContextProvider provider;
if (useDatabase)
{
    // Like the server does at its start: postgres delivers binary data as hex, and names as localized strings.
    JsonConverterRegistry.RegisterConverter(new LocalizedStringJsonConverter());
    JsonConverterRegistry.RegisterConverter(new BinaryAsHexJsonConverter());
    provider = new PersistenceContextProvider(NullLoggerFactory.Instance, null);
}
else
{
    var inMemoryProvider = new InMemoryPersistenceContextProvider();
    await new Season6(inMemoryProvider, NullLoggerFactory.Instance).CreateInitialDataAsync(1, false).ConfigureAwait(false);
    provider = inMemoryProvider;
}

using var dataSource = new GameConfigurationDataSource(NullLogger<GameConfigurationDataSource>.Instance, provider);
var configuration = (GameConfiguration)await dataSource.GetOwnerAsync().ConfigureAwait(false);
var context = await dataSource.GetContextAsync(CancellationToken.None).ConfigureAwait(false);
var report = await new MomuOverlay(context, configuration).ApplyAsync(catalog).ConfigureAwait(false);

await File.WriteAllTextAsync(args[1], report.ToMarkdown()).ConfigureAwait(false);
Console.WriteLine($"Items compared:    {report.ComparedItems}");
Console.WriteLine($"Monsters compared: {report.ComparedMonsters}");
Console.WriteLine($"Entries changed:   {report.Changes.Count} ({report.Changes.Sum(c => c.Value.Count)} values)");
Console.WriteLine($"Not in OpenMU:     {report.Missing.Count}");
Console.WriteLine($"Not taken over:    {report.Skipped.Count}");

if (useDatabase && report.Changes.Count > 0)
{
    await context.SaveChangesAsync().ConfigureAwait(false);
    Console.WriteLine("Saved into the database.");
}
else if (useDatabase)
{
    Console.WriteLine("The database has the values of the catalog already.");
}
else
{
    Console.WriteLine("Dry run: nothing saved.");
}

return 0;
