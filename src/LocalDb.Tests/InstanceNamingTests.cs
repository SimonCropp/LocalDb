// What is added to the name and the directory of an instance is decided by static state, which is
// changed here. An instance another fixture starts meanwhile would be named with it, so these run alone.

[TestFixture]
[NonParallelizable]
public class InstanceNamingTests
{
    const string suffix = "_worktree_1A2B3C4D";

    bool originalDetected;
    string? originalSuffix;

    [SetUp]
    public void SetUp()
    {
        originalDetected = AiCliDetector.Detected;
        originalSuffix = WorktreeDetector.Suffix;
        AiCliDetector.Detected = false;
        WorktreeDetector.Suffix = null;
    }

    [TearDown]
    public void TearDown()
    {
        AiCliDetector.Detected = originalDetected;
        WorktreeDetector.Suffix = originalSuffix;
    }

    [Test]
    public void DirectoryParameter_ShouldBeUsed()
    {
        // Without AI detection, and outside a linked worktree, an explicit directory parameter is
        // used verbatim.
        using var customDirectory = new TempDirectory();
        var instance = new SqlInstance("DirectoryTest", TestDbBuilder.CreateTable, directory: customDirectory);
        try
        {
            var actualDirectory = instance.Wrapper.Directory;
            AreEqual(customDirectory.Path, actualDirectory, "The directory parameter should be used, not overwritten");
        }
        finally
        {
            instance.Cleanup();
        }
    }

    [Test]
    public void DirectoryParameter_LeafIsPrefixed_WhenAiDetected()
    {
        // With AI detection, the leaf segment of an explicit directory is prefixed so AI
        // and human runs don't share a template folder even with caller-supplied paths.
        AiCliDetector.Detected = true;

        var customDirectory = Path.Combine(Path.GetTempPath(), "CustomLocalDbDirectory");
        var expectedDirectory = Path.Combine(Path.GetTempPath(), "chatbot_CustomLocalDbDirectory");
        var instance = new SqlInstance("DirectoryTestAi", TestDbBuilder.CreateTable, directory: customDirectory);
        try
        {
            AreEqual(expectedDirectory, instance.Wrapper.Directory);
        }
        finally
        {
            instance.Cleanup();
        }
    }

    [Test]
    public async Task NameAndDirectory_AreSuffixed_InLinkedWorktree()
    {
        WorktreeDetector.Suffix = suffix;

        var instance = new SqlInstance("WorktreeTest", TestDbBuilder.CreateTable);
        try
        {
            AreEqual(@"(LocalDb)\WorktreeTest_worktree_1A2B3C4D", instance.ServerName);
            AreEqual("WorktreeTest_worktree_1A2B3C4D", Path.GetFileName(instance.Wrapper.Directory));

            await using var database = await instance.Build();
            var data = await TestDbBuilder.AddData(database);
            Contains(data, await TestDbBuilder.GetData(database));
        }
        finally
        {
            instance.Cleanup();
        }
    }

    [Test]
    public void Name()
    {
        AreEqual("Name", InstanceNaming.Name("Name"));

        WorktreeDetector.Suffix = suffix;
        AreEqual("Name_worktree_1A2B3C4D", InstanceNaming.Name("Name"));
        AreEqual("Name_worktree_1A2B3C4D", InstanceNaming.Name("Name_worktree_1A2B3C4D"));

        AiCliDetector.Detected = true;
        AreEqual("chatbot_Name_worktree_1A2B3C4D", InstanceNaming.Name("Name"));
        AreEqual("chatbot_Name_worktree_1A2B3C4D", InstanceNaming.Name("chatbot_Name_worktree_1A2B3C4D"));

        WorktreeDetector.Suffix = null;
        AreEqual("chatbot_Name", InstanceNaming.Name("Name"));
    }

    [Test]
    public void Directory()
    {
        AreEqual(@"C:\Data\Name", InstanceNaming.Directory(@"C:\Data\Name"));

        WorktreeDetector.Suffix = suffix;
        AreEqual(@"C:\Data\Name_worktree_1A2B3C4D", InstanceNaming.Directory(@"C:\Data\Name"));
        AreEqual(@"C:\Data\Name_worktree_1A2B3C4D", InstanceNaming.Directory(@"C:\Data\Name\"));
        AreEqual(@"C:\Data\Name_worktree_1A2B3C4D", InstanceNaming.Directory(@"C:\Data\Name_worktree_1A2B3C4D"));

        AiCliDetector.Detected = true;
        AreEqual(@"C:\Data\chatbot_Name_worktree_1A2B3C4D", InstanceNaming.Directory(@"C:\Data\Name"));

        WorktreeDetector.Suffix = null;
        AreEqual(@"C:\Data\chatbot_Name", InstanceNaming.Directory(@"C:\Data\Name"));
    }
}
