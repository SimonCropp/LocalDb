[TestFixture]
public class TestDbNamerTests
{
    const string directory = @"C:\LocalDb\TheDbContext";

    [Test]
    public void Short() =>
        AreEqual("TheNamespace.TheClass_TheMethod", TestDbNamer.Derive("TheNamespace.TheClass", "TheMethod", directory));

    [Test]
    public void LongestThatIsNotShortened()
    {
        var member = new string('a', 128 - "TheClass_".Length);
        AreEqual($"TheClass_{member}", TestDbNamer.Derive("TheClass", member, directory));
    }

    [Test]
    public void LongIsShortenedAndUnique()
    {
        var member = new string('a', 200);
        var first = TestDbNamer.Derive("TheClass", $"{member}1", directory);
        var second = TestDbNamer.Derive("TheClass", $"{member}2", directory);
        AreEqual(128, first.Length);
        That(first, Does.StartWith("TheClass_aaa"));
        AreNotEqual(first, second);
        AreEqual(first, TestDbNamer.Derive("TheClass", $"{member}1", directory));
    }

    [Test]
    public void LongDirectory()
    {
        var longDirectory = $@"C:\{new string('d', 180)}";
        var name = TestDbNamer.Derive("TheClass", new('a', 100), longDirectory);
        AreEqual(259, Path.Combine(longDirectory, $"{name}_log.ldf").Length);
    }

    // SQL Server rejects the path, and that says what the problem is
    [Test]
    public void DirectoryWithNoRoom() =>
        AreEqual(9, TestDbNamer.Derive("TheClass", "TheMethod", $@"C:\{new string('d', 300)}").Length);

    [Test]
    public void DoesNotSplitSurrogatePair([Values(110, 111)] int prefix)
    {
        var name = TestDbNamer.Derive("TheClass", new string('a', prefix) + string.Concat(Enumerable.Repeat("😀", 20)), directory);
        AreEqual(name, Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(name)));
    }

    [Test]
    public async Task LongestNameIsAccepted()
    {
        using var instance = new SqlInstance<TestDbContext>(
            _ => new(_.Options),
            storage: Storage.FromSuffix<TestDbContext>("LongestName"));
        await using (var database = await instance.BuildForTest("TheClass", new('a', 300)))
        {
            AreEqual(128, database.Name.Length);
            AreEqual(0, await database.Count<TestEntity>());
        }

        instance.Cleanup();
    }

    [Test]
    public async Task LongestPathIsAccepted()
    {
        // Leaves less than the 128 characters SQL Server allows for a name
        var directory = Path.Combine(Path.GetTempPath(), "LocalDb", "LongestPath").PadRight(180, 'x');
        using var instance = new SqlInstance<TestDbContext>(
            _ => new(_.Options),
            storage: new("LongestPath", directory));
        await using (var database = await instance.BuildForTest("TheClass", new('a', 300)))
        {
            AreEqual(259, Path.Combine(instance.Wrapper.Directory, $"{database.Name}_log.ldf").Length);
            AreEqual(0, await database.Count<TestEntity>());
        }

        instance.Cleanup();
    }
}
