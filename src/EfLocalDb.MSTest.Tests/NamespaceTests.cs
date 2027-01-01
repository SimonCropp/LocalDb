namespace SameNamespace;

// Two classes that differ only by class name, which has to be part of the database name.
// Otherwise they use the same database, and each replaces the one the other is using.
[TestClass]
public class FirstTests :
    LocalDbTestBase<TheDbContext>
{
    [TestMethod]
    public void DatabaseName() =>
        Assert.AreEqual("SameNamespace.FirstTests_DatabaseName", Database.Name);
}

[TestClass]
public class SecondTests :
    LocalDbTestBase<TheDbContext>
{
    [TestMethod]
    public void DatabaseName() =>
        Assert.AreEqual("SameNamespace.SecondTests_DatabaseName", Database.Name);

    // With the name of the class this is more than SQL Server allows
    [TestMethod]
    public void LongName_Aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa() =>
        Assert.StartsWith("SameNamespace.SecondTests_LongName_", Database.Name);
}
