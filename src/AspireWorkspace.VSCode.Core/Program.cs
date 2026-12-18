using System.Text;
using AspireWorkspace;
using AspireWorkspace.VSCode;
using AspireWorkspace.VSCode.Protocol;

// stdout carries protocol frames only; diagnostics go to stderr, which the extension shows in its output channel.
var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = false, NewLine = "\n" };
var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var handlers = WorkspaceHandlers.ForProcess().Create();
var server = new NdjsonServer(input, output, handlers);
var monitor = new ChangeMonitor(WorkspaceSettings.Load, TimeSpan.FromSeconds(2));
var monitoring = monitor.RunAsync(server, cts.Token);

var exit = await server.RunAsync(cts.Token).ConfigureAwait(false);
await cts.CancelAsync().ConfigureAwait(false);
await monitoring.ConfigureAwait(false);
return exit;
