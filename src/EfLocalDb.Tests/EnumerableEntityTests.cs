[TestFixture]
public class EnumerableEntityTests
{
    static SqlInstance<EnumerableDbContext> instance = new(_ => new(_.Options));

    [OneTimeTearDown]
    public void Cleanup() =>
        instance.Cleanup();

    [Test]
    public async Task Multiple()
    {
        await using var database = await instance.Build();
        var single = new EnumerableEntity {Name = "single"};
        var nested = new List<object>
        {
            new EnumerableEntity {Name = "nested"},
            new TestEntity {Property = "nested"}
        };
        await database.AddData(single, nested);
        AreEqual(2, await database.Count<EnumerableEntity>());
        AreEqual(1, await database.Count<TestEntity>());

        await database.RemoveData(single, nested);
        AreEqual(0, await database.Count<EnumerableEntity>());
        AreEqual(0, await database.Count<TestEntity>());
    }

    // Binds to the overload that takes an IEnumerable<object>
    [Test]
    public async Task Alone()
    {
        await using var database = await instance.Build();
        var entity = new EnumerableEntity {Name = "alone"};
        await database.AddData(entity);
        AreEqual("alone", (await database.Single<EnumerableEntity>()).Name);

        await database.RemoveData(entity);
        AreEqual(0, await database.Count<EnumerableEntity>());
    }

    public class EnumerableDbContext(DbContextOptions options) :
        DbContext(options)
    {
        public DbSet<TestEntity> TestEntities { get; set; } = null!;
        public DbSet<EnumerableEntity> EnumerableEntities { get; set; } = null!;
    }

    public class EnumerableEntity :
        IEnumerable<string>
    {
        public int Id { get; set; }
        public string Name { get; set; } = null!;
        public IEnumerator<string> GetEnumerator() => Enumerable.Repeat(Name, 1).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
