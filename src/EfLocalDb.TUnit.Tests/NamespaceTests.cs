namespace SameNamespace;

// Two classes that differ only by class name, which has to be part of the database name.
// Otherwise they use the same database, and each replaces the one the other is using.
public class FirstTests :
    LocalDbTestBase<TheDbContext>
{
    [Test]
    public async Task DatabaseName() =>
        await Assert.That(Database.Name).IsEqualTo("SameNamespace.FirstTests_DatabaseName");
}

public class SecondTests :
    LocalDbTestBase<TheDbContext>
{
    [Test]
    public async Task DatabaseName() =>
        await Assert.That(Database.Name).IsEqualTo("SameNamespace.SecondTests_DatabaseName");
}
