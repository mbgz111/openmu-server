namespace MuTrueborn.Configuration;

using System.Globalization;
using System.Text;

/// <summary>
/// What an overlay changed, and what it couldn't take over.
/// </summary>
public sealed class OverlayReport
{
    /// <summary>Gets the changed values, grouped by the entry (e.g. "Item 0:0 Kris").</summary>
    public SortedDictionary<string, List<string>> Changes { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the entries of the catalog which the configuration doesn't have yet.</summary>
    public List<string> Missing { get; } = [];

    /// <summary>Gets the values which couldn't be taken over, with the reason.</summary>
    public List<string> Skipped { get; } = [];

    /// <summary>Gets or sets the number of items of the configuration which were compared.</summary>
    public int ComparedItems { get; set; }

    /// <summary>Gets or sets the number of items which the configuration has, but which aren't equipment and were left as they are.</summary>
    public int LeftItems { get; set; }

    /// <summary>Gets or sets the number of monsters of the configuration which were compared.</summary>
    public int ComparedMonsters { get; set; }

    /// <summary>
    /// Adds a changed value.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="field">The field.</param>
    /// <param name="oldValue">The old value.</param>
    /// <param name="newValue">The new value.</param>
    public void Changed(string entry, string field, object? oldValue, object? newValue)
    {
        if (!this.Changes.TryGetValue(entry, out var list))
        {
            list = [];
            this.Changes[entry] = list;
        }

        list.Add(string.Create(CultureInfo.InvariantCulture, $"{field}: {oldValue ?? "-"} -> {newValue ?? "-"}"));
    }

    /// <summary>
    /// Writes the report as markdown.
    /// </summary>
    /// <returns>The markdown text.</returns>
    public string ToMarkdown()
    {
        var builder = new StringBuilder();
        builder.AppendLine("# MOMU catalog overlay");
        builder.AppendLine();
        builder.AppendLine(CultureInfo.InvariantCulture, $"- Items compared: {this.ComparedItems}");
        builder.AppendLine(CultureInfo.InvariantCulture, $"- Items left as they are (not equipment): {this.LeftItems}");
        builder.AppendLine(CultureInfo.InvariantCulture, $"- Monsters compared: {this.ComparedMonsters}");
        builder.AppendLine(CultureInfo.InvariantCulture, $"- Entries changed: {this.Changes.Count} ({this.Changes.Sum(c => c.Value.Count)} values)");
        builder.AppendLine(CultureInfo.InvariantCulture, $"- Catalog entries not in the configuration: {this.Missing.Count}");
        builder.AppendLine(CultureInfo.InvariantCulture, $"- Values not taken over: {this.Skipped.Count}");
        builder.AppendLine();
        builder.AppendLine("## Changes");
        foreach (var (entry, changes) in this.Changes)
        {
            builder.AppendLine(CultureInfo.InvariantCulture, $"- **{entry}**: {string.Join("; ", changes)}");
        }

        builder.AppendLine();
        builder.AppendLine("## Not taken over");
        this.Skipped.ForEach(s => builder.AppendLine(CultureInfo.InvariantCulture, $"- {s}"));
        builder.AppendLine();
        builder.AppendLine("## Not in the configuration");
        this.Missing.ForEach(s => builder.AppendLine(CultureInfo.InvariantCulture, $"- {s}"));
        return builder.ToString();
    }
}
