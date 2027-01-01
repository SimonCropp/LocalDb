// Verifies that, in a linked git worktree, every name/directory that flows into a SqlInstance carries
// the suffix of that worktree. Like the chatbot_ prefix, it is applied in the Storage constructor, so
// all entry points pick it up. How a worktree is recognized is covered by WorktreeDetectorTests in LocalDb.Tests.

// The suffix is static, so an instance another fixture starts meanwhile would be named with it
[TestFixture]
[NonParallelizable]
public class WorktreeSuffixTests
{
    class FakeContext;

    bool detected;
    string? suffix;

    [SetUp]
    public void SetUp()
    {
        detected = AiCliDetector.Detected;
        suffix = WorktreeDetector.Suffix;
        AiCliDetector.Detected = false;
        WorktreeDetector.Suffix = "_worktree_1A2B3C4D";
    }

    [TearDown]
    public void TearDown()
    {
        AiCliDetector.Detected = detected;
        WorktreeDetector.Suffix = suffix;
    }

    [Test]
    public void FromSuffix_SuffixesNameAndDirectory()
    {
        var storage = Storage.FromSuffix<FakeContext>("Worker1");

        That(storage.Name, Is.EqualTo("FakeContext_Worker1_worktree_1A2B3C4D"));
        That(Path.GetFileName(storage.Directory), Is.EqualTo("FakeContext_Worker1_worktree_1A2B3C4D"));
    }

    [Test]
    public void CustomStorage_SuffixesNameAndDirectoryLeaf()
    {
        var storage = new Storage("MyCustomInstance", @"C:\TestDatabases\MyApp");

        That(storage.Name, Is.EqualTo("MyCustomInstance_worktree_1A2B3C4D"));
        That(storage.Directory, Is.EqualTo(@"C:\TestDatabases\MyApp_worktree_1A2B3C4D"));
    }

    [Test]
    public void CustomStorage_TakesPrefixAndSuffix_WhenAiDetected()
    {
        AiCliDetector.Detected = true;

        var storage = new Storage("MyCustomInstance", @"C:\TestDatabases\MyApp");

        That(storage.Name, Is.EqualTo("chatbot_MyCustomInstance_worktree_1A2B3C4D"));
        That(storage.Directory, Is.EqualTo(@"C:\TestDatabases\chatbot_MyApp_worktree_1A2B3C4D"));
    }

    [Test]
    public void CustomStorage_LeavesUserInputAlone_WhenNotInWorktree()
    {
        WorktreeDetector.Suffix = null;

        var storage = new Storage("MyCustomInstance", @"C:\TestDatabases\MyApp");

        That(storage.Name, Is.EqualTo("MyCustomInstance"));
        That(storage.Directory, Is.EqualTo(@"C:\TestDatabases\MyApp"));
    }
}
