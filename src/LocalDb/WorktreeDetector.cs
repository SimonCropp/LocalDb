using System.Security.Cryptography;

/// <summary>
/// Detects when the running code is in a linked git worktree, and names instances for it.
/// <para>
/// An instance belongs to the user of the machine. So two worktrees of one repository that used the same
/// name would each rebuild the template, and replace databases, while the other was using them. With the
/// suffix in place the same tests can run in several worktrees at once.
/// </para>
/// <para>
/// The main checkout of a repository is not a linked worktree, so names there are left alone.
/// </para>
/// </summary>
static class WorktreeDetector
{
    static WorktreeDetector() =>
        Suffix = FindSuffix(AppContext.BaseDirectory);

    public const string SuffixPrefix = "_worktree_";

    /// <summary>
    /// What is appended to names, for example <c>_worktree_1A2B3C4D</c>. Null when not in a linked worktree.
    /// </summary>
    public static string? Suffix { get; set; }

    /// <summary>
    /// Appends <see cref="Suffix"/> to <paramref name="name"/> when in a linked worktree.
    /// Idempotent — a name that already ends with <see cref="Suffix"/> is returned unchanged.
    /// </summary>
    public static string SuffixIfDetected(string name)
    {
        if (Suffix is null || name.EndsWith(Suffix, StringComparison.Ordinal))
        {
            return name;
        }

        return name + Suffix;
    }

    /// <summary>
    /// Appends <see cref="Suffix"/> to the leaf segment of <paramref name="directory"/> when in a linked
    /// worktree, so worktrees do not share an on-disk template folder even when callers supply an explicit
    /// directory.
    /// Idempotent — a leaf that already ends with <see cref="Suffix"/> is returned unchanged.
    /// </summary>
    public static string SuffixDirectoryIfDetected(string directory)
    {
        if (Suffix is null)
        {
            return directory;
        }

        return SuffixIfDetected(TrimSeparators(directory));
    }

    /// <summary>
    /// Looks for the nearest <c>.git</c> at or above <paramref name="start"/>. It is a directory in the main
    /// checkout, and a file that points at the real git directory in both a linked worktree and a submodule.
    /// </summary>
    internal static string? FindSuffix(string start)
    {
        try
        {
            for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
            {
                var git = Path.Combine(directory.FullName, ".git");
                if (Directory.Exists(git))
                {
                    return null;
                }

                if (!File.Exists(git))
                {
                    continue;
                }

                if (IsLinkedWorktree(directory.FullName, git))
                {
                    return BuildSuffix(directory.FullName);
                }

                return null;
            }
        }
        catch (Exception exception)
        {
            // only costs the isolation between worktrees, so not worth failing a test run over. Everything is
            // caught since a .git file with a path that cannot be parsed throws differently on .NET Framework
            LocalDbLogging.LogIfVerbose($"Failed to detect a git worktree from: {start}. {exception.Message}");
        }

        return null;
    }

    /// <summary>
    /// Git keeps the state of each linked worktree in <c>worktrees/NAME</c> inside the git directory of the
    /// repository, with a <c>commondir</c> file that points back at the repository. That file is what tells a
    /// worktree from a submodule, and from a path that happens to contain a directory named worktrees.
    /// The parents are included since a submodule of a linked worktree is kept under that worktree's directory.
    /// </summary>
    static bool IsLinkedWorktree(string root, string gitFile)
    {
        const string marker = "gitdir:";
        var content = File.ReadAllText(gitFile).Trim();
        if (!content.StartsWith(marker, StringComparison.Ordinal))
        {
            return false;
        }

        // can be relative to the worktree: git worktree add --relative-paths
        var gitDirectory = Path.GetFullPath(Path.Combine(root, content[marker.Length..].Trim()));
        for (var directory = new DirectoryInfo(gitDirectory); directory.Parent is not null; directory = directory.Parent)
        {
            if (directory.Parent.Name == "worktrees" &&
                File.Exists(Path.Combine(directory.FullName, "commondir")))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// A hash, and not the name of the worktree, so the length is fixed: an instance name is limited to 128
    /// characters, and it is part of the path of every database file.
    /// </summary>
    static string BuildSuffix(string root)
    {
        // casing and a trailing separator depend on how the process was started
        var normalized = TrimSeparators(root).ToUpperInvariant();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return SuffixPrefix + Convert.ToHexString(hash)[..8];
    }

    static string TrimSeparators(string path) =>
        path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}
