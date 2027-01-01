using System.Data;

// Mutates LocalDbSettings.PoolSize, which is a global, so it must not overlap other fixtures.
[TestFixture]
[NonParallelizable]
public class ConnectionReleaseTests
{
    static SqlInstance<RequiredDbContext> instance = null!;
    static ushort originalPoolSize;

    [OneTimeSetUp]
    public void SetUp()
    {
        originalPoolSize = LocalDbSettings.PoolSize;
        LocalDbSettings.PoolSize = 1;
        instance = new(_ => new(_.Options));
    }

    [OneTimeTearDown]
    public void TearDown()
    {
        LocalDbSettings.PoolSize = originalPoolSize;
        instance.Cleanup();
    }

    [Test]
    public async Task FailedSeed()
    {
        await ThrowsAsync<DbUpdateException>(
            () => instance.Build("FailedSeed", [new RequiredEntity {Name = null!}]));
        AreEqual(0, await CountConnections("FailedSeed"));
    }

    [Test]
    public async Task FailedSharedSeed()
    {
        using var sharedInstance = new SqlInstance<RequiredDbContext>(
            _ => new(_.Options),
            storage: Storage.FromSuffix<RequiredDbContext>("FailedSharedSeed"));
        await ThrowsAsync<DbUpdateException>(
            () => sharedInstance.BuildShared([new RequiredEntity {Name = null!}]));
        AreEqual(0, await CountConnections("Shared", sharedInstance));
        sharedInstance.Cleanup();
    }

    [Test]
    public async Task SharedTransactionEndedByTest([Values] bool commit)
    {
        var database = await instance.BuildShared(useTransaction: true);
        await End(database, commit);
        await database.DisposeAsync();
        AreEqual(ConnectionState.Closed, database.Connection.State);
    }

    [Test]
    public async Task PooledTransactionEndedByTest([Values] bool commit)
    {
        await using (var database = await BuildPooled())
        {
            await database.AddData(new RequiredEntity {Name = "value"});
            await End(database, commit);
        }

        await AssertPoolIsClean();
    }

    // For example a stored procedure with a rollback in its catch block.
    // What runs after it is no longer in a transaction, so is not rolled back.
    [Test]
    public async Task PooledTransactionEndedBySql()
    {
        await using (var database = await BuildPooled())
        {
            await using var command = database.Connection.CreateCommand();
            command.Transaction = database.Transaction;
            command.CommandText =
                """
                rollback;
                insert into RequiredEntities (Name) values ('value');
                """;
            await command.ExecuteNonQueryAsync();
        }

        await AssertPoolIsClean();
    }

    // Disposing twice must not release the database twice
    [Test]
    public async Task PooledDisposedTwice()
    {
        var first = await BuildPooled();
        await first.DisposeAsync();
        await first.DisposeAsync();

        await using var second = await BuildPooled();
        var third = BuildPooled();
        AreNotSame(third, await Task.WhenAny(third, Task.Delay(500)), "The only database in the pool was leased twice");
        await second.DisposeAsync();
        await (await third).DisposeAsync();
    }

    [Test]
    public async Task UntrackedInTransaction()
    {
        await using var database = await BuildPooled();
        var first = new RequiredEntity {Name = "first"};
        var second = new RequiredEntity {Name = "second"};
        await database.AddDataUntracked(first, second);
        AreEqual(2, await database.Count<RequiredEntity>());
        await database.RemoveDataUntracked(first, second);
        AreEqual(0, await database.Count<RequiredEntity>());
    }

    // The pool has one database, so without a timeout this would wait forever if that was never returned
    static Task<SqlDatabase<RequiredDbContext>> BuildPooled() =>
        instance.BuildPooled().WaitAsync(TimeSpan.FromSeconds(30));

    static Task End(SqlDatabase<RequiredDbContext> database, bool commit)
    {
        if (commit)
        {
            return database.Transaction!.CommitAsync();
        }

        return database.Transaction!.RollbackAsync();
    }

    static async Task AssertPoolIsClean()
    {
        await using var database = await BuildPooled();
        AreEqual("Pooled1", database.Name);
        AreEqual(0, await database.Count<RequiredEntity>());
        await database.AddData(new RequiredEntity {Name = "value"});
    }

    static async Task<int> CountConnections(string name, SqlInstance<RequiredDbContext>? target = null)
    {
        await using var connection = new SqlConnection((target ?? instance).MasterConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "select count(*) from sys.dm_exec_sessions where database_id = db_id(@name) and is_user_process = 1";
        command.Parameters.AddWithValue("name", name);
        return (int) (await command.ExecuteScalarAsync())!;
    }

    public class RequiredDbContext(DbContextOptions options) :
        DbContext(options)
    {
        public DbSet<RequiredEntity> RequiredEntities { get; set; } = null!;
    }

    public class RequiredEntity
    {
        public int Id { get; set; }
        public string Name { get; set; } = null!;
    }
}
