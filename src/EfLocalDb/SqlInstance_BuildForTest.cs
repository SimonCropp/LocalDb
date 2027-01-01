namespace EfLocalDb;

public partial class SqlInstance<TDbContext>
    where TDbContext : DbContext
{
    // For the test base classes. Not the overload of Build that takes the path of a file, since that
    // removes what follows the last dot, which in the full name of a type is the name of the class.
    internal Task<SqlDatabase<TDbContext>> BuildForTest(string type, string member) =>
        Build(TestDbNamer.Derive(type, member, Wrapper.Directory));
}
