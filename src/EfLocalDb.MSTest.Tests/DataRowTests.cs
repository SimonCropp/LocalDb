// The rows of a test can run at the same time, so each needs its own database
[TestClass]
public class DataRowTests :
    LocalDbTestBase<TheDbContext>
{
    [TestMethod]
    [DataRow("one", 1)]
    [DataRow("two", 2)]
    public void NameHasArguments(string text, int number) =>
        Assert.AreEqual($"DataRowTests_NameHasArguments_{text} {number}", Database.Name);

    [TestMethod]
    [DataRow("a/b")]
    [DataRow("a\\b")]
    [DataRow("a]b")]
    [DataRow("a[b")]
    [DataRow("it's")]
    [DataRow("a\"b")]
    [DataRow("a;b--")]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("end.")]
    [DataRow("line\r\nbreak\0")]
    [DataRow("é名😀")]
    [DataRow(null)]
    public void AnyText(string? text) =>
        Assert.StartsWith("DataRowTests_AnyText_", Database.Name);

    [TestMethod]
    [DataRow(new[] {1, 2})]
    public void Array(int[] values) =>
        Assert.StartsWith("DataRowTests_Array_", Database.Name);

    [TestMethod]
    [DynamicData(nameof(LongText))]
    public void Long(string text) =>
        Assert.StartsWith("DataRowTests_Long_", Database.Name);

    public static IEnumerable<object[]> LongText =>
    [
        [new string('a', 128)],
        [new string('a', 10000)]
    ];
}
