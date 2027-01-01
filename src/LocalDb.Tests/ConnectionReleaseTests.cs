// Mutates LocalDbSettings.PoolSize, which is a global, so it must not overlap other fixtures.
[TestFixture]
[NonParallelizable]
public class ConnectionReleaseTests
{
    static DateTime timestamp = new(2000, 1, 1);

    [Test]
    public async Task SharedTransactionEndedByTest([Values] bool commit, [Values] bool async)
    {
        using var instance = new SqlInstance("SharedTransactionEnded", TestDbBuilder.CreateTable, timestamp: timestamp);
        var database = await instance.BuildShared(useTransaction: true);
        if (commit)
        {
            database.Transaction!.Commit();
        }
        else
        {
            database.Transaction!.Rollback();
        }

        if (async)
        {
            await database.DisposeAsync();
        }
        else
        {
            // ReSharper disable once MethodHasAsyncOverload
            database.Dispose();
        }

        AreEqual(ConnectionState.Closed, database.Connection.State);
        instance.Cleanup();
    }

    [Test]
    public async Task PooledLeaseIsReturnedWhenOpenFails()
    {
        var name = "PooledOpenFailure";
        LocalDbApi.StopAndDelete(name);
        DirectoryFinder.Delete(name);

        var originalPoolSize = LocalDbSettings.PoolSize;
        LocalDbSettings.PoolSize = 1;
        // By default SqlClient waits 10 seconds and then tries again when a database can not be opened,
        // and then throws the same exception for the next 5 seconds without trying
        var originalBuilder = LocalDbSettings.connectionBuilder;
        LocalDbSettings.ConnectionBuilder(_ =>
        {
            originalBuilder?.Invoke(_);
            _.ConnectRetryCount = 0;
            _.PoolBlockingPeriod = PoolBlockingPeriod.NeverBlock;
        });
        try
        {
            using var wrapper = new Wrapper(name, DirectoryFinder.Find(name));
            wrapper.Start(timestamp, TestDbBuilder.CreateTable);
            await wrapper.AwaitStart();

            var (first, firstName) = await wrapper.OpenPooledDatabase();
            await first.DisposeAsync();
            wrapper.ReleasePooled(firstName);

            await using var master = new SqlConnection(wrapper.MasterConnectionString);
            await master.OpenAsync();
            await master.ExecuteCommandAsync($"alter database [{firstName}] set offline with rollback immediate;");
            await ThrowsAsync<SqlException>(() => wrapper.OpenPooledDatabase());
            await master.ExecuteCommandAsync($"alter database [{firstName}] set online;");

            // The pool has one database, so this would wait forever if that was not returned
            var (second, secondName) = await wrapper.OpenPooledDatabase().WaitAsync(TimeSpan.FromSeconds(30));
            AreEqual(firstName, secondName);
            await second.DisposeAsync();
            wrapper.ReleasePooled(secondName);
            wrapper.DeleteInstance();
        }
        finally
        {
            LocalDbSettings.PoolSize = originalPoolSize;
            LocalDbSettings.connectionBuilder = originalBuilder;
        }
    }
}
