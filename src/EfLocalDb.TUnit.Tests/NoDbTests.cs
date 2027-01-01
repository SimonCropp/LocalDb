public class NoDbTests :
    LocalDbTestBase<TheDbContext>
{
    [Test]
    [NoDb]
    public async Task HasNoDatabase() =>
        await Assert.That(Database).IsNull();

    [Test]
    [NoDb]
    public async Task ArrangeDataIsNull() =>
        await Assert.That(ArrangeData).IsNull();

    [Test]
    [NoDb]
    public async Task ActDataThrows()
    {
        var exception = await Assert.That(() => _ = ActData).Throws<Exception>();
        await Assert.That(exception!.Message).Contains("[NoDb]");
    }

    [Test]
    [NoDb]
    public async Task IsRecording() =>
        await Assert.That(Recording.IsRecording()).IsTrue();

    [Test]
    [NoDb]
    public async Task ResetThrows() =>
        await Assert.That(Reset).Throws<Exception>();

    [Test]
    [NoDb]
    public Task Combinations()
    {
        string[] inputs = ["a", "bb"];
        return Combination()
            .Verify(_ => _.Length, inputs)
            .Snapshot(
                """
                {
                  a : 1,
                  bb: 2
                }
                """);
    }

    [Test]
    public async Task UnmarkedMethodHasDatabase() =>
        await Assert.That(Database).IsNotNull();
}

[NoDb]
public class ClassLevelNoDbTests :
    LocalDbTestBase<TheDbContext>
{
    [Test]
    public async Task HasNoDatabase() =>
        await Assert.That(Database).IsNull();

    [Test]
    [PooledDb]
    public async Task MethodOverridesClass() =>
        await Assert.That(Database.Transaction).IsNotNull();
}
