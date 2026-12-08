using System.Text;

namespace FoxOffice.Core;

public static class Csv
{
    public static List<List<string>> Parse(string text)
    {
        var rows = new List<List<string>>(); var row = new List<string>(); var field = new StringBuilder();
        bool quoted = false, afterQuote = false, endedRow = false, any = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i]; any = true;
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else { quoted = false; afterQuote = true; }
                }
                else field.Append(c);
                continue;
            }
            if (c == ',' ) { row.Add(field.ToString()); field.Clear(); endedRow = false; afterQuote = false; }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString()); field.Clear(); rows.Add(row); row = new List<string>(); endedRow = true; afterQuote = false;
            }
            else if (c == '"')
            {
                if (field.Length != 0 || afterQuote) throw new FormatException($"Unexpected quote at offset {i}.");
                quoted = true; afterQuote = false; endedRow = false;
            }
            else { if (afterQuote) throw new FormatException($"Unexpected character after quote at offset {i}."); field.Append(c); endedRow = false; }
        }
        if (quoted) throw new FormatException("Unterminated quoted CSV field.");
        if (any && (!endedRow || field.Length != 0 || row.Count != 0)) { row.Add(field.ToString()); rows.Add(row); }
        return rows;
    }

    public static string Serialize(IEnumerable<IEnumerable<string>> rows)
    {
        var output = new StringBuilder();
        foreach (var row in rows) output.AppendJoin(',', row.Select(Escape)).Append("\r\n");
        return output.ToString();
    }
    private static string Escape(string value)
    {
        bool quote = value.IndexOfAny([',', '"', '\r', '\n']) >= 0 || value.StartsWith(' ') || value.EndsWith(' ');
        return quote ? '"' + value.Replace("\"", "\"\"") + '"' : value;
    }
}
