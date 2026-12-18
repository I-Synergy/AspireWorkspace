using System.CommandLine;
using AspireWorkspace.Control;

namespace AspireWorkspace.Tool.Cli;

internal static class StatusCommand
{
    public static Command Create(WorkspaceCliContext context)
    {
        var json = new Option<bool>("--json") { Description = "Write machine-readable JSON (schemaVersion, domain, port, crlPort, directory, gateway, ca)." };
        var command = new Command("status", "Show the gateway state, settings and CA status without changing anything.");
        command.Options.Add(json);
        command.SetAction(parse =>
        {
            var report = StatusReport.Create(context.LoadSettings());
            if (parse.GetValue(json))
            {
                context.Out.WriteLine(report.ToJson());
                return 0;
            }

            context.Out.WriteLine(report.Gateway.Running
                ? $"Gateway: running (pid {report.Gateway.Pid}, port {report.Gateway.Port})"
                : "Gateway: not running (start it with 'aspire-workspace start')");
            context.Out.WriteLine($"Domain: {report.Domain}   Port: {report.Port}   CRL port: {report.CrlPort}");
            context.Out.WriteLine($"Directory: {report.Directory}");
            context.Out.WriteLine(!report.Ca.Exists
                ? "CA: missing (run 'aspire-workspace init')"
                : $"CA: valid until {report.Ca.NotAfter:yyyy-MM-dd}, system trust: {(report.Ca.Trusted switch { true => "yes", false => "no", null => "unknown" })}");
            return 0;
        });
        return command;
    }
}
