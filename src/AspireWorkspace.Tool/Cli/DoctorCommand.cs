using System.CommandLine;
using AspireWorkspace.Tool.Doctor;

namespace AspireWorkspace.Tool.Cli;

internal static class DoctorCommand
{
    public static Command Create(WorkspaceCliContext context)
    {
        var command = new Command("doctor", "Check certificates, port, directory, name resolution, trust and every live service.");
        command.SetAction(async (_, cancellationToken) =>
        {
            var checks = await new DoctorRunner(context.LoadSettings(), context.Now()).RunAsync(cancellationToken);
            foreach (var check in checks)
            {
                var tag = check.Status switch { DoctorStatus.Ok => "ok  ", DoctorStatus.Warning => "warn", _ => "FAIL" };
                context.Out.WriteLine($"[{tag}] {check.Name}: {check.Detail}");
            }

            var failed = checks.Count(c => c.Status == DoctorStatus.Failed);
            context.Out.WriteLine(failed == 0 ? "No blocking problems found." : $"{failed} problem(s) need attention.");
            return failed == 0 ? 0 : 1;
        });
        return command;
    }
}
