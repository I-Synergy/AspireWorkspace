using System.Text.RegularExpressions;

namespace AspireWorkspace;

/// <summary>Validation of service names. A name becomes a DNS label and a directory name, so it is restricted to <c>[a-z0-9-]</c>.</summary>
public static partial class ServiceName
{
    /// <summary>Returns <see langword="true"/> when <paramref name="name"/> is a lower-case DNS label of at most 63 characters.</summary>
    /// <param name="name">The candidate name.</param>
    public static bool IsValid(string? name) => name is not null && Pattern().IsMatch(name);

    /// <summary>Throws when <paramref name="name"/> is not a valid service name.</summary>
    /// <param name="name">The candidate name.</param>
    /// <exception cref="ArgumentException">The name is invalid.</exception>
    public static void EnsureValid(string? name)
    {
        if (!IsValid(name))
        {
            throw new ArgumentException($"'{name}' is not a valid workspace service name. Use 1-63 lower-case letters, digits or '-', starting and ending with a letter or digit.", nameof(name));
        }
    }

    [GeneratedRegex("^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$")]
    private static partial Regex Pattern();
}
