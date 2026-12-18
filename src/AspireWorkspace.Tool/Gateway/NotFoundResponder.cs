
using System.Text;

namespace AspireWorkspace.Tool.Gateway;

/// <summary>The graceful 404 for unknown hosts: tells the developer which services the gateway knows.</summary>
internal static class NotFoundResponder
{
    public static async Task WriteAsync(HttpContext context, WorkspaceSettings settings, IReadOnlyList<string> services)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        context.Response.ContentType = "text/plain; charset=utf-8";
        var builder = new StringBuilder();
        builder.AppendLine($"AspireWorkspace: no service is published for host '{context.Request.Host.Host}'.");
        builder.AppendLine();
        if (services.Count == 0)
        {
            builder.AppendLine("No services are published right now. Start an AppHost that calls PublishToWorkspace(\"<name>\").");
        }
        else
        {
            builder.AppendLine("Known services:");
            foreach (var name in services)
            {
                builder.AppendLine($"  {settings.StableUrl(name)}");
            }
        }

        builder.AppendLine();
        builder.AppendLine("Run 'aspire-workspace list' or 'aspire-workspace doctor' for details.");
        await context.Response.WriteAsync(builder.ToString());
    }

}
