namespace MuTrueborn.Configuration;

using Microsoft.Extensions.Logging;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence;

/// <summary>
/// Applies a MOMU catalog to the freshly created configuration of the demo mode (in memory, no database).
/// </summary>
public static class DemoCatalog
{
    /// <summary>
    /// The environment variable with the path of the catalog which <c>momu-import</c> wrote.
    /// Without it, or when the file is missing, the demo keeps the plain data of OpenMU.
    /// </summary>
    public const string PathVariableName = "MU_TRUEBORN_CATALOG";

    /// <summary>
    /// Applies the catalog of <see cref="PathVariableName"/>, if there is one.
    /// A failure is logged and doesn't stop the server: the demo should start in any case.
    /// </summary>
    /// <param name="contextProvider">The context provider with the created configuration.</param>
    /// <param name="loggerFactory">The logger factory.</param>
    /// <returns>The task.</returns>
    public static async Task ApplyIfConfiguredAsync(IPersistenceContextProvider contextProvider, ILoggerFactory loggerFactory)
    {
        var logger = loggerFactory.CreateLogger(typeof(DemoCatalog));
        var path = Environment.GetEnvironmentVariable(PathVariableName);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            logger.LogInformation("No MOMU catalog ({Variable}), the demo uses the data of OpenMU.", PathVariableName);
            return;
        }

        try
        {
            var catalog = await CatalogFile.ReadAsync(path).ConfigureAwait(false);
            using var dataSource = new GameConfigurationDataSource(loggerFactory.CreateLogger<GameConfigurationDataSource>(), contextProvider);
            var configuration = (GameConfiguration)await dataSource.GetOwnerAsync().ConfigureAwait(false);
            var context = await dataSource.GetContextAsync(CancellationToken.None).ConfigureAwait(false);
            var report = await new MomuOverlay(context, configuration).ApplyAsync(catalog).ConfigureAwait(false);
            await context.SaveChangesAsync().ConfigureAwait(false);
            logger.LogInformation("MOMU catalog applied: {Entries} entries changed, {Skipped} values not taken over.", report.Changes.Count, report.Skipped.Count);
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidOperationException)
        {
            logger.LogError(ex, "The MOMU catalog {Path} couldn't be applied, the demo uses the data of OpenMU.", path);
        }
    }
}
