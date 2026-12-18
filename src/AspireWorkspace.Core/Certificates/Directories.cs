namespace AspireWorkspace.Certificates;

internal static class Directories
{
    public static void EnsureCreated(string path) => AspireWorkspace.Endpoints.DirectoryPermissions.Create(path);
}
