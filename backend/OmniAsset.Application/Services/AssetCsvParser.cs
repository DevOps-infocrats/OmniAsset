using System.Text;

namespace OmniAsset.Application.Services;

internal static class AssetCsvParser
{
    public static List<List<string>> Parse(string content)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < content.Length; i++)
        {
            var ch = content[i];

            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(ch);
                }

                continue;
            }

            if (ch == '"' && field.Length == 0)
            {
                inQuotes = true;
            }
            else if (ch == ',')
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if (ch == '\r' || ch == '\n')
            {
                row.Add(field.ToString());
                field.Clear();

                if (row.Any(value => !string.IsNullOrWhiteSpace(value)))
                    rows.Add(row);

                row = new List<string>();

                if (ch == '\r' && i + 1 < content.Length && content[i + 1] == '\n')
                    i++;
            }
            else
            {
                field.Append(ch);
            }
        }

        if (inQuotes)
            throw new FormatException("CSV contains an unclosed quoted field.");

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());

            if (row.Any(value => !string.IsNullOrWhiteSpace(value)))
                rows.Add(row);
        }

        return rows;
    }
}
