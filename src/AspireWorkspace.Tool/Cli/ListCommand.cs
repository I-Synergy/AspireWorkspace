using System.CommandLine;
using System.Text.Json;
using AspireWorkspace.Control.Services;

namespace AspireWorkspace.Tool.Cli;

internal static class ListCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static Command Create(WorkspaceCliContext context)
    {
        var json = new Option<bool>("--json") { Description = "Write machine-readable JSON." };
        var command = new Command("list", "List the live services published by AppHosts.");
        var file = WorkspaceFileOption.Create();
        command.Options.Add(json);
        command.Options.Add(file);
        command.SetAction(parse =>
        {
            var settings = context.LoadSettings();
            var scope = WorkspaceFileOption.ReadScope(context, parse.GetValue(file));
            if (scope.Error is not null)
            {
                context.Error.WriteLine(scope.Error);
                return 1;
            }

            var rows = ServiceList.Read(settings, scope.Names).ToList();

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
