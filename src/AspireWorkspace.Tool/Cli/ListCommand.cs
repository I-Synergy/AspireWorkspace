using System.CommandLine;
using System.Text.Json;
using AspireWorkspace.Endpoints;

namespace AspireWorkspace.Tool.Cli;

internal static class ListCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static Command Create(WorkspaceCliContext context)
    {
        var json = new Option<bool>("--json") { Description = "Write machine-readable JSON." };
        var command = new Command("list", "List the live services published by AppHosts.");
        command.Options.Add(json);
        command.SetAction(parse =>
        {
            var settings = context.LoadSettings();
            var byName = new EndpointDirectoryReader(settings.DirectoryPath).ReadLiveByName();
            var rows = byName.OrderBy(p => p.Key, StringComparer.Ordinal)
                .SelectMany(p => p.Value.Select((entry, index) => new ListRow(
                    entry.Name,
                    entry.Endpoints.FirstOrDefault(e => e.Scheme == "https")?.Url,
                    entry.Endpoints.FirstOrDefault(e => e.Scheme == "http")?.Url,
                    settings.StableUrl(entry.Name),
                    entry.AppHostPid,
                    entry.UpdatedUtc,
                    index == 0)))
                .ToList();

            if (parse.GetValue(json))
            {
                context.Out.WriteLine(JsonSerializer.Serialize(rows, JsonOptions));
                return 0;
            }

            if (rows.Count == 0)
            {
                context.Out.WriteLine("No live services. Start an AppHost that calls PublishToWorkspace(\"<name>\").");
                return 0;
            }

            WriteTable(context.Out, rows);
            return 0;
        });
        return command;
    }

    private static void WriteTable(TextWriter output, List<ListRow> rows)
    {
        string[] headers = ["NAME", "HTTPS", "HTTP", "STABLE URL", "PID", "ACTIVE"];
        var cells = rows.Select(r => new[] { r.Name, r.Https ?? "-", r.Http ?? "-", r.StableUrl, r.AppHostPid.ToString(System.Globalization.CultureInfo.InvariantCulture), r.Active ? "yes" : "fallback" }).ToList();
        var widths = headers.Select((h, i) => Math.Max(h.Length, cells.Max(c => c[i].Length))).ToArray();
        output.WriteLine(string.Join("  ", headers.Select((h, i) => h.PadRight(widths[i]))).TrimEnd());
        foreach (var row in cells)
        {
            output.WriteLine(string.Join("  ", row.Select((c, i) => c.PadRight(widths[i]))).TrimEnd());
        }
    }
}
