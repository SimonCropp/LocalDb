namespace SameNamespace;

// Two classes that differ only by class name, which has to be part of the database name.
// Otherwise they use the same database, and each replaces the one the other is using.
[TestFixture]
public class FirstTests :
    LocalDbTestBase<TheDbContext>
{
    [Test]
    public void DatabaseName() =>
        AreEqual("SameNamespace.FirstTests_DatabaseName", Database.Name);
}

[TestFixture]
public class SecondTests :
    LocalDbTestBase<TheDbContext>
{
    [Test]
    public void DatabaseName() =>
        AreEqual("SameNamespace.SecondTests_DatabaseName", Database.Name);

    [TestCase("a]b")]
    [TestCase("it's")]
    [TestCase("a/b")]
    [TestCase(new[] {1, 2})]
    public void AnyArgument(object argument) =>
        That(Database.Name, Does.StartWith("SameNamespace.SecondTests_AnyArgument_"));
}
