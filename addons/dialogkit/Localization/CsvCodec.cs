using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace DialogKit.Localization;

/// <summary>RFC 4180 CSV parsing and formatting (quotes doubled, quoted fields may hold commas and newlines).</summary>
internal static class CsvCodec
{
    /// <summary>Splits CSV text into rows of unescaped fields. Accepts LF and CRLF; a leading BOM is ignored.</summary>
    public static List<List<string>> Parse(string csv)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        var i = csv.Length > 0 && csv[0] == '﻿' ? 1 : 0;

        while (i < csv.Length)
        {
            var c = csv[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < csv.Length && csv[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n') i++;
                row.Add(field.ToString());
                field.Clear();
                rows.Add(row);
                row = new List<string>();
            }
            else
            {
                field.Append(c);
            }
            i++;
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }
        return rows.FindAll(r => !(r.Count == 1 && r[0].Length == 0));
    }

    /// <summary>Formats one row. Fields are quoted only when they contain a comma, quote or line break.</summary>
    public static string FormatRow(IEnumerable<string> fields) => string.Join(",", fields.Select(Escape));

    private static string Escape(string field) =>
        field.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0 ? "\"" + field.Replace("\"", "\"\"") + "\"" : field;
}
