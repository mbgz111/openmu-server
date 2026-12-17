namespace MuTrueborn.Configuration;

using System.Text.Json;
using System.Text.Json.Serialization;
using MuTrueborn.MomuImport;

/// <summary>
/// Reads a catalog which was written by <c>momu-import</c>.
/// </summary>
public static class CatalogFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate,
    };

    /// <summary>
    /// Reads the catalog from a JSON file.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The catalog.</returns>
    public static async Task<Catalog> ReadAsync(string path)
    {
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<Catalog>(stream, Options).ConfigureAwait(false)
               ?? throw new InvalidDataException($"The file {path} contains no catalog.");
    }
}
