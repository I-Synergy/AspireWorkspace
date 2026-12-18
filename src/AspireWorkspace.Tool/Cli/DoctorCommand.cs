using System.CommandLine;
using AspireWorkspace.Control.Doctor;

namespace AspireWorkspace.Tool.Cli;

internal static class DoctorCommand
{
    public static Command Create(WorkspaceCliContext context)
    {
        var json = new Option<bool>("--json") { Description = "Write machine-readable JSON (schemaVersion, ok, checks[id, name, status, detail, fix]). The exit code is unchanged." };
        var command = new Command("doctor", "Check certificates, port, directory, name resolution, trust and every live service.");
        var file = WorkspaceFileOption.Create();
        command.Options.Add(json);
        command.Options.Add(file);
        command.SetAction(async (parse, cancellationToken) =>
        {
            var scope = WorkspaceFileOption.ReadScope(context, parse.GetValue(file));
            if (scope.Error is not null)
            {
                context.Error.WriteLine(scope.Error);
                return 1;
            }

            var checks = await new DoctorRunner(context.LoadSettings(), context.Now(), scope.Names).RunAsync(cancellationToken);
            var failed = checks.Count(c => c.Status == DoctorStatus.Failed);

            if (parse.GetValue(json))
            {
                context.Out.WriteLine(DoctorReport.Create(checks).ToJson());
                return failed == 0 ? 0 : 1;
            }

            foreach (var check in checks)
            {
                var tag = check.Status switch { DoctorStatus.Ok => "ok  ", DoctorStatus.Warning => "warn", _ => "FAIL" };
                context.Out.WriteLine($"[{tag}] {check.Name}: {check.Detail}");
            }

            context.Out.WriteLine(failed == 0 ? "No blocking problems found." : $"{failed} problem(s) need attention.");
            return failed == 0 ? 0 : 1;
        });
        return command;
    }
}
