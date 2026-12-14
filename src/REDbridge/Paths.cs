using System.Diagnostics.CodeAnalysis;

namespace REDbridge;

/// <summary>
/// Disk paths and depot paths (docs/linux.md, Paths). A depot path is the game's name for a
/// resource, <c>base\...</c>, always with backslashes, and is hashed and written into files as it
/// is. A disk path is a file on this machine. On Windows both use <c>\</c>, so they mix freely; on
/// Linux they must not.
/// </summary>
internal static class Paths
{
    /// <summary>
    /// A disk path from a client. Off Windows a <c>\</c> is taken as a separator: clients written
    /// on Windows join folders with it, and a <c>\</c> inside a Linux file name is never wanted here.
    /// </summary>
    [return: NotNullIfNotNull(nameof(path))]
    public static string? Disk(string? path) => path is null || OperatingSystem.IsWindows() ? path : path.Replace('\\', '/');

    /// <summary>A depot path (<c>base\...</c> or <c>base/...</c>) as a path under a folder on disk.</summary>
    public static string Under(string folder, string depot) =>
        Path.Combine(folder, depot.Replace('/', '\\').Trim('\\').Replace('\\', Path.DirectorySeparatorChar));

    /// <summary>
    /// The file a depot path names under a folder, or null. Depot paths ignore case and Linux file
    /// names do not, so off Windows a file whose name differs only in case is found too, the first
    /// match in ordinal order at each level when several differ only in case.
    /// </summary>
    public static string? FindUnder(string folder, string depot)
    {
        var exact = Under(folder, depot);
        if (File.Exists(exact) || OperatingSystem.IsWindows())
        {
            return File.Exists(exact) ? exact : null;
        }
        var parts = depot.Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
        var at = folder;
        for (var i = 0; i < parts.Length; i++)
        {
            if (!Directory.Exists(at))
            {
                return null;
            }
            var last = i == parts.Length - 1;
            var next = (last ? Directory.EnumerateFiles(at) : Directory.EnumerateDirectories(at))
                .Where(p => string.Equals(Path.GetFileName(p), parts[i], StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.Ordinal)
                .FirstOrDefault();
            if (next is null)
            {
                return null;
            }
            at = next;
        }
        return at;
    }
}
