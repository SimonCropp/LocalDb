using System.Data;

[TestFixture]
public class Tests
{
    static SqlInstance<TestDbContext> instance;
    static bool callbackCalled;

    [Test]
    public async Task SeedData()
    {
        var entity = new TestEntity
        {
            Property = "prop"
        };
        using var database = await instance.Build([entity]);
        NotNull(await database.Context.TestEntities.FindAsync(entity.Id));
        True(callbackCalled);
    }

    [Test]
    public async Task ServiceScope()
    {
        static void Add(List<object?> objects, IServiceProvider provider)
        {
            objects.Add(provider.GetService<SqlConnection>());
            objects.Add(provider.GetService<TestDbContext>());
        }

        using var database = await instance.Build();
        await using var asyncScope = database.CreateAsyncScope();
        await using var providerAsyncScope = ((IServiceProvider)database).CreateAsyncScope();
        await using var scopeFactoryAsyncScope = ((IServiceScopeFactory)database).CreateAsyncScope();
        using var scope = database.CreateScope();
        var list = new List<object?>();
        Add(list, database);
        Add(list, scope.ServiceProvider);
        Add(list, asyncScope.ServiceProvider);
        Add(list, providerAsyncScope.ServiceProvider);
        Add(list, scopeFactoryAsyncScope.ServiceProvider);

        for (var outerIndex = 0; outerIndex < list.Count; outerIndex++)
        {
            var item = list[outerIndex];
            NotNull(item);
            for (var innerIndex = 0; innerIndex < list.Count; innerIndex++)
            {
                if (innerIndex == outerIndex)
                {
                    continue;
                }
                var nested = list[innerIndex];
                AreNotEqual(item, nested);
            }
        }
    }

    [Test]
    public async Task ServiceScopeContextUsesConnectionOfScope()
    {
        using var database = await instance.Build();
        SqlConnection connection;
        using (var scope = database.CreateScope())
        {
            connection = scope.ServiceProvider.GetRequiredService<SqlConnection>();
            var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            AreSame(connection, context.Database.Connection);
            AreNotSame(database.Connection, connection);
        }

        AreEqual(ConnectionState.Closed, connection.State);
        AreEqual(ConnectionState.Open, database.Connection.State);
    }

    [Test]
    public async Task FailedSeedClosesConnection()
    {
        await ThrowsAsync<InvalidOperationException>(
            () => instance.Build("FailedSeed", ["not an entity"]));

        using var connection = new SqlConnection(instance.MasterConnectionString);
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = "select count(*) from sys.dm_exec_sessions where database_id = db_id('FailedSeed') and is_user_process = 1";
        AreEqual(0, (int) (await command.ExecuteScalarAsync())!);
    }

    [Test]
    public async Task AddData()
    {
        var entity = new TestEntity
        {
            Property = "prop"
        };
        using var database = await instance.Build();
        await database.AddData(entity);
        NotNull(await database.Context.TestEntities.FindAsync(entity.Id));
        True(callbackCalled);
    }

    [Test]
    public async Task AddDataUntracked()
    {
        var entity = new TestEntity
        {
            Property = "prop"
        };
        using var database = await instance.Build();
        await database.AddDataUntracked(entity);
        NotNull(await database.Context.TestEntities.FindAsync(entity.Id));
        True(callbackCalled);
    }

    [Test]
    public async Task AddDataMultiple()
    {
        var entity1 = new TestEntity
        {
            Id = 1,
            Property = "prop"
        };
        var entity2 = new TestEntity
        {
            Id = 2,
            Property = "prop"
        };
        using var database = await instance.Build();
        await database.AddData(entity1, entity2);
        var entities = database.Context.TestEntities;
        NotNull(await entities.FindAsync(entity1.Id));
        NotNull(await entities.FindAsync(entity2.Id));
        True(callbackCalled);
    }

    [Test]
    public async Task AddDataUntrackedMultiple()
    {
        var entity1 = new TestEntity
        {
            Id = 1,
            Property = "prop"
        };
        var entity2 = new TestEntity
        {
            Id = 2,
            Property = "prop"
        };
        using var database = await instance.Build();
        await database.AddDataUntracked(entity1, entity2);
        var entities = database.Context.TestEntities;
        NotNull(await entities.FindAsync(entity1.Id));
        NotNull(await entities.FindAsync(entity2.Id));
        True(callbackCalled);
    }

    [Test]
    public async Task AddDataUntracked_VerifiesEntitiesNotTrackedInMainContext()
    {
        // This test verifies that AddDataUntracked actually uses an untracked context
        // Bug: AddDataUntracked incorrectly adds entities to Context instead of context (local variable)
        var entity = new TestEntity
        {
            Id = 100,
            Property = "untracked"
        };
        using var database = await instance.Build();

        // Before adding, ChangeTracker should be empty
        AreEqual(0, database.Context.ChangeTracker.Entries().Count());

        // Add data using untracked context
        await database.AddDataUntracked(entity);

        // The entity should NOT be tracked in the main context
        // (The bug causes it to be tracked because it adds to Context instead of context)
        AreEqual(0, database.Context.ChangeTracker.Entries().Count());

        // But the entity should exist in the database
        var retrieved = await database.Context.TestEntities.FindAsync(entity.Id);
        NotNull(retrieved);
        AreEqual("untracked", retrieved.Property);
    }

    [Test]
    public async Task SuffixedContext()
    {
        using var instance = new SqlInstance<TestDbContext>(
            connection => new(connection),
            storage: Storage.FromSuffix<TestDbContext>("ClassicSuffix"));

        var entity = new TestEntity
        {
            Property = "prop"
        };
        using var database = await instance.Build([entity]);
        NotNull(await database.Context.TestEntities.FindAsync(entity.Id));
        instance.Cleanup();
    }

#if DEBUG
    [Test]
    public async Task Defined_TimeStamp()
    {
        var dateTime = DateTime.Now;
        using var instance = new SqlInstance<TestDbContext>(
            connection => new(connection),
            context => context.CreateOnExistingDb(),
            timestamp: dateTime,
            storage: Storage.FromSuffix<TestDbContext>("Classic_Defined_TimeStamp"));

        using var database = await instance.Build();
        AreEqual(dateTime, File.GetCreationTime(instance.Wrapper.DataFile));
        instance.Cleanup();
    }

    [Test]
    public async Task Assembly_TimeStamp()
    {
        using var instance = new SqlInstance<TestDbContext>(
            connection => new(connection),
            storage: Storage.FromSuffix<TestDbContext>("Classic_Assembly_TimeStamp"));

        using var database = await instance.Build();
        AreEqual(Timestamp.LastModified<Tests>(), File.GetCreationTime(instance.Wrapper.DataFile));
        instance.Cleanup();
    }

    [Test]
    public async Task Delegate_TimeStamp()
    {
        using var instance = new SqlInstance<TestDbContext>(
            connection => new(connection),
            context => context.CreateOnExistingDb(),
            Storage.FromSuffix<TestDbContext>("Classic_Delegate_TimeStamp"));

        using var database = await instance.Build();
        AreEqual(Timestamp.LastModified<Tests>(), File.GetCreationTime(instance.Wrapper.DataFile));
        instance.Cleanup();
    }
#endif

    [Test]
    public async Task Secondary()
    {
        var entity = new TestEntity
        {
            Property = "prop"
        };
        using var database = await instance.Build();
        using (var data = database.NewDbContext())
        {
            data.TestEntities.Add(entity);
            await data.SaveChangesAsync();
        }

        using (var data = database.NewDbContext())
        {
            NotNull(await data.TestEntities.FindAsync(entity.Id));
        }

        True(callbackCalled);
    }

    [Test]
    public async Task NewDbContext()
    {
        using var database = await instance.Build();
        using var data = database.NewDbContext();
        AreNotEqual(database.Context, data);
        True(callbackCalled);
    }

    [Test]
    public async Task Simple()
    {
        var entity = new TestEntity
        {
            Property = "Item1"
        };
        using var database = await instance.Build([entity]);
        NotNull(await database.Context.TestEntities.FindAsync(entity.Id));
        True(callbackCalled);
    }

    static Tests() =>
        instance = new(
            connection => new(connection),
            storage: Storage.FromSuffix<TestDbContext>("Classic"),
            callback: (_, _) =>
            {
                callbackCalled = true;
                return Task.CompletedTask;
            });

    [OneTimeTearDown]
    public void Cleanup()
    {
        instance.Cleanup();
        instance.Dispose();
    }
}
