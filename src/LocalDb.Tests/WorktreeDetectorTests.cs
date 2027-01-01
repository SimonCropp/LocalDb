// The directories made up here are laid out as git lays them out. In each, the code under test is
// run from a directory some way below the root of the checkout, as a test is from its output directory.

[TestFixture]
public class WorktreeDetectorTests
{
    [Test]
    public void MainCheckout()
    {
        using var temp = new TempDirectory();
        var main = MainCheckout(temp, "main");

        IsNull(WorktreeDetector.FindSuffix(Output(main)));
    }

    [Test]
    public void LinkedWorktree()
    {
        using var temp = new TempDirectory();
        var main = MainCheckout(temp, "main");
        var worktree = LinkedWorktree(temp, main, "feature");

        var suffix = WorktreeDetector.FindSuffix(Output(worktree));

        That(suffix, Does.Match("^_worktree_[0-9A-F]{8}$"));
    }

    // git worktree add --relative-paths
    [Test]
    public void LinkedWorktree_RelativePath()
    {
        using var temp = new TempDirectory();
        var main = MainCheckout(temp, "main");
        var worktree = LinkedWorktree(temp, main, "feature");
        PointTo(worktree, "../main/.git/worktrees/feature");

        IsNotNull(WorktreeDetector.FindSuffix(Output(worktree)));
    }

    // A worktree is often kept inside the main checkout, so the nearest .git is the one that counts
    [Test]
    public void LinkedWorktree_InsideMainCheckout()
    {
        using var temp = new TempDirectory();
        var main = MainCheckout(temp, "main");
        var worktree = LinkedWorktree(main, main, "feature");

        IsNotNull(WorktreeDetector.FindSuffix(Output(worktree)));
        IsNull(WorktreeDetector.FindSuffix(Output(main)));
    }

    [Test]
    public void LinkedWorktrees_DifferFromEachOther()
    {
        using var temp = new TempDirectory();
        var main = MainCheckout(temp, "main");
        var first = LinkedWorktree(temp, main, "first");
        var second = LinkedWorktree(temp, main, "second");

        AreNotEqual(
            WorktreeDetector.FindSuffix(Output(first)),
            WorktreeDetector.FindSuffix(Output(second)));
    }

    // every project in a worktree, and every process it starts, has to come to the same name
    [Test]
    public void LinkedWorktree_IsTheSameFromAnywhereInIt()
    {
        using var temp = new TempDirectory();
        var main = MainCheckout(temp, "main");
        var worktree = LinkedWorktree(temp, main, "feature");

        var expected = WorktreeDetector.FindSuffix(worktree);

        IsNotNull(expected);
        AreEqual(expected, WorktreeDetector.FindSuffix(Output(worktree)));
        AreEqual(expected, WorktreeDetector.FindSuffix(Output(worktree) + Path.DirectorySeparatorChar));
        AreEqual(expected, WorktreeDetector.FindSuffix(worktree + Path.DirectorySeparatorChar));
        AreEqual(expected, WorktreeDetector.FindSuffix(Output(worktree).ToUpperInvariant()));
        AreEqual(expected, WorktreeDetector.FindSuffix(Output(worktree).ToLowerInvariant()));
    }

    // A submodule has a .git file too, but a repository has only the one copy of it
    [Test]
    public void Submodule()
    {
        using var temp = new TempDirectory();
        var main = MainCheckout(temp, "main");
        var submodule = Submodule(main, Path.Combine(main, ".git"));

        IsNull(WorktreeDetector.FindSuffix(Output(submodule)));
    }

    [Test]
    public void Submodule_OfLinkedWorktree()
    {
        using var temp = new TempDirectory();
        var main = MainCheckout(temp, "main");
        var worktree = LinkedWorktree(temp, main, "feature");
        var submodule = Submodule(worktree, Path.Combine(main, ".git", "worktrees", "feature"));

        IsNotNull(WorktreeDetector.FindSuffix(Output(submodule)));
    }

    [Test]
    public void Submodule_BelowDirectoryNamedWorktrees()
    {
        using var temp = new TempDirectory();
        var main = MainCheckout(Path.Combine(temp, "worktrees"), "main");
        var submodule = Submodule(main, Path.Combine(main, ".git"));

        IsNull(WorktreeDetector.FindSuffix(Output(submodule)));
    }

    [TestCase("")]
    [TestCase("not a git file")]
    [TestCase("gitdir:")]
    [TestCase("gitdir: ../gone/.git/worktrees/gone")]
    [TestCase("gitdir: \0")]
    public void UnusableGitFile(string content)
    {
        using var temp = new TempDirectory();
        var directory = Path.Combine(temp, "checkout");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, ".git"), content);

        IsNull(WorktreeDetector.FindSuffix(Output(directory)));
    }

    [Test]
    public void NoRepository()
    {
        using var temp = new TempDirectory();

        IsNull(WorktreeDetector.FindSuffix(Output(temp)));
    }

    static string MainCheckout(string parent, string name)
    {
        var root = Path.Combine(parent, name);
        Directory.CreateDirectory(Path.Combine(root, ".git"));
        return root;
    }

    static string LinkedWorktree(string parent, string main, string name)
    {
        var gitDirectory = Path.Combine(main, ".git", "worktrees", name);
        Directory.CreateDirectory(gitDirectory);
        File.WriteAllText(Path.Combine(gitDirectory, "commondir"), "../..\n");

        var root = Path.Combine(parent, name);
        Directory.CreateDirectory(root);
        PointTo(root, gitDirectory.Replace('\\', '/'));
        return root;
    }

    static string Submodule(string parent, string parentGitDirectory)
    {
        var gitDirectory = Path.Combine(parentGitDirectory, "modules", "library");
        Directory.CreateDirectory(gitDirectory);

        var root = Path.Combine(parent, "library");
        Directory.CreateDirectory(root);
        PointTo(root, Path.GetRelativePath(root, gitDirectory).Replace('\\', '/'));
        return root;
    }

    static void PointTo(string root, string gitDirectory) =>
        File.WriteAllText(Path.Combine(root, ".git"), $"gitdir: {gitDirectory}\n");

    static string Output(string root)
    {
        var output = Path.Combine(root, "src", "Tests", "bin", "Debug");
        Directory.CreateDirectory(output);
        return output;
    }
}
