class ServiceScope(DbContext context, SqlConnection connection) :
    IServiceScope,
    IServiceProvider,
    IAsyncDisposable
{
    public void Dispose()
    {
        context.Dispose();
        connection.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        await context.DisposeAsync();
        await connection.DisposeAsync();
    }

    public IServiceProvider ServiceProvider => this;

    public object? GetService(Type type)
    {
        if (type == typeof(SqlConnection))
        {
            return connection;
        }

        if (type == context.GetType())
        {
            return context;
        }

        return null;
    }
}