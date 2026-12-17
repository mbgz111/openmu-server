namespace MuTrueborn.MomuImport.Parsing;

using System.Text;

/// <summary>
/// Reads the whitespace separated MOMU tables (Monster.txt, Gate.txt, MapManager.txt).
/// Values in double quotes may contain spaces. <c>//</c> starts a comment;
/// the last comment line which starts with <c>//Index</c> before the data is the header.
/// </summary>
internal static class TextTable
{
    /// <summary>Splits a line into its values, honoring double quotes.</summary>
    public static List<string> Tokenize(string line)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        var hasToken = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"')
            {
                inQuotes = !inQuotes;
                hasToken = true;
            }
            else if (!inQuotes && c == '/' && i + 1 < line.Length && line[i + 1] == '/')
            {
                break;
            }
            else if (!inQuotes && char.IsWhiteSpace(c))
            {
                if (hasToken)
                {
                    result.Add(current.ToString());
                    current.Clear();
                    hasToken = false;
                }
            }
            else
            {
                current.Append(c);
                hasToken = true;
            }
        }

        if (hasToken)
        {
            result.Add(current.ToString());
        }

        return result;
    }

    /// <summary>
    /// Reads all data rows of a table file.
    /// </summary>
    /// <param name="lines">The lines of the file.</param>
    /// <param name="columns">The column names to use; when null, they are taken from the <c>//Index</c> header line.</param>
    /// <param name="warnings">Receives the problems.</param>
    /// <param name="fileName">The file name, for the warnings.</param>
    public static List<TableRow> Read(IEnumerable<string> lines, IReadOnlyList<string>? columns, List<string> warnings, string fileName)
    {
        var rows = new List<TableRow>();
        var header = columns;
        var lineNumber = 0;
        foreach (var rawLine in lines)
        {
            lineNumber++;
            var trimmed = rawLine.Trim();
            if (trimmed.StartsWith("//", StringComparison.Ordinal))
            {
                if (columns is null && trimmed.TrimStart('/').TrimStart().StartsWith("Index", StringComparison.OrdinalIgnoreCase))
                {
                    header = Tokenize(trimmed.TrimStart('/'));
                }

                continue;
            }

            var values = Tokenize(trimmed);
            if (values.Count == 0 || (values.Count == 1 && values[0].Equals("end", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (header is null)
            {
                warnings.Add($"{fileName}:{lineNumber}: data before any header, skipped");
                continue;
            }

            if (values.Count < header.Count)
            {
                warnings.Add($"{fileName}:{lineNumber}: {values.Count} values for {header.Count} columns, skipped");
                continue;
            }

            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < header.Count; i++)
            {
                row[header[i]] = values[i].Trim();
            }

            for (var i = header.Count; i < values.Count; i++)
            {
                row[$"Extra{i - header.Count + 1}"] = values[i].Trim();
            }

            rows.Add(new TableRow(row));
        }

        return rows;
    }
}
