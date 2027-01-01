namespace EfLocalDb;

public static class DbContextExtensions
{
    internal static IEnumerable<object> ExpandEnumerable(IEnumerable<object> entities, IEnumerable<IEntityType> entityTypes)
    {
        var clrTypes = entityTypes.Select(_ => _.ClrType).ToHashSet();

        // A single entity that is also an IEnumerable<object> binds to the overloads that take many
        if (clrTypes.Contains(entities.GetType()))
        {
            yield return entities;
            yield break;
        }

        foreach (var entity in entities)
        {
            if (entity is IEnumerable enumerable &&
                !clrTypes.Contains(entity.GetType()))
            {
                foreach (var nested in enumerable)
                {
                    yield return nested;
                }

                continue;
            }

            yield return entity;
        }
    }

    public static Task AddData<TDbContext>(this TDbContext context, IEnumerable<object> entities)
        where TDbContext : DbContext =>
        context.AddData(entities, context.Model.GetEntityTypes());

    public static Task AddData<TDbContext>(this TDbContext context, params object[] entities)
        where TDbContext : DbContext =>
        context.AddData((IEnumerable<object>) entities);

    internal static Task AddData<TDbContext>(this TDbContext context, IEnumerable<object> entities, IEnumerable<IEntityType> entityTypes)
        where TDbContext : DbContext
    {
        foreach (var entity in ExpandEnumerable(entities, entityTypes))
        {
            context.Add(entity);
        }

        return context.SaveChangesAsync();
    }

    public static Task RemoveData<TDbContext>(this TDbContext context, IEnumerable<object> entities)
        where TDbContext : DbContext =>
        context.RemoveData(entities, context.Model.GetEntityTypes());

    public static Task RemoveData<TDbContext>(this TDbContext context, params object[] entities)
        where TDbContext : DbContext =>
        context.RemoveData((IEnumerable<object>) entities);

    internal static Task RemoveData<TDbContext>(this TDbContext context, IEnumerable<object> entities, IEnumerable<IEntityType> entityTypes)
        where TDbContext : DbContext
    {
        foreach (var entity in ExpandEnumerable(entities, entityTypes))
        {
            context.Remove(entity);
        }

        return context.SaveChangesAsync();
    }
}
