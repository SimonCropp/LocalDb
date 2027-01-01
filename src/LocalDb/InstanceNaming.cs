/// <summary>
/// Turns the name and directory a caller asked for into the ones used, so that an AI CLI session and a person,
/// and two worktrees of one repository, never share an instance. Both are needed: the directory's leaf is what
/// <see cref="DirectoryCleaner"/> takes the name of the instance from.
/// </summary>
static class InstanceNaming
{
    public static string Name(string name) =>
        AiCliDetector.PrefixIfDetected(WorktreeDetector.SuffixIfDetected(name));

    public static string Directory(string directory) =>
        AiCliDetector.PrefixDirectoryIfDetected(WorktreeDetector.SuffixDirectoryIfDetected(directory));
}
