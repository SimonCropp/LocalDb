using System.Data;

[TestFixture]
public class ServiceScopeTests
{
    static SqlInstance<TestDbContext> instance = new(
        _ => new(_.Options),
        storage: Storage.FromSuffix<TestDbContext>("ServiceScope"));

    [OneTimeTearDown]
    public void Cleanup() =>
        instance.Cleanup();

    [Test]
    public async Task ContextUsesConnectionOfScope()
    {
        await using var database = await instance.Build();
        await using var scope = database.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        var connection = scope.ServiceProvider.GetRequiredService<SqlConnection>();
        AreSame(connection, context.Database.GetDbConnection());
        AreNotSame(database.Connection, connection);
    }

    [Test]
    public async Task DisposeClosesOnlyConnectionOfScope()
    {
        await using var database = await instance.Build();
        SqlConnection connection;
        using (var scope = database.CreateScope())
        {
            connection = scope.ServiceProvider.GetRequiredService<SqlConnection>();
            AreEqual(ConnectionState.Open, connection.State);
        }

        AreEqual(ConnectionState.Closed, connection.State);
        AreEqual(ConnectionState.Open, database.Connection.State);
    }

    // What is written in a transaction can only be seen through the connection that has the transaction
    [Test]
    public async Task InTransaction()
    {
        await using var database = await instance.BuildShared(useTransaction: true);
        await database.AddData(new TestEntity {Property = "value"});

        await using (var scope = database.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            AreEqual(1, await context.TestEntities.CountAsync());
            context.Add(new TestEntity {Property = "fromScope"});
            await context.SaveChangesAsync();
        }

        AreEqual(2, await database.Count<TestEntity>());
    }

    // A command on the connection that has the transaction fails unless the transaction is set on the
    // command, which code that gets a connection from a scope does not do. So that is a separate connection.
    [Test]
    public async Task ConnectionIsUsableInTransaction()
    {
        await using var database = await instance.BuildShared(useTransaction: true);
        await using var scope = database.CreateAsyncScope();
        var connection = scope.ServiceProvider.GetRequiredService<SqlConnection>();
        await using var command = connection.CreateCommand();
        command.CommandText = "select count(*) from TestEntities";
        AreEqual(0, (int) (await command.ExecuteScalarAsync())!);
    }

    [Test]
    public async Task SharedIsReadOnly()
    {
        await using var database = await instance.BuildShared();
        await using var scope = database.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        context.Add(new TestEntity {Property = "value"});
        await ThrowsAsync<Exception>(() => context.SaveChangesAsync());
    }
}
