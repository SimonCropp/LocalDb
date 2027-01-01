using System.Security.Cryptography;

static class TestDbNamer
{
    // The longest name SQL Server allows for a database
    const int maxNameLength = 128;

    // The longest path SQL Server allows for a file
    const int maxPathLength = 259;

    public static string Derive(string type, string member, string directory)
    {
        var name = $"{type}_{member}";

        // The log file has the longest path
        var directoryLength = Path.Combine(directory, "_log.ldf").Length;
        var maxLength = Math.Min(maxNameLength, maxPathLength - directoryLength);
        if (name.Length <= maxLength)
        {
            return name;
        }

        // The hash is of the whole name, so names that only differ in the part that is removed stay unique
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..8];
        var length = Math.Max(maxLength - hash.Length - 1, 0);
        if (length > 0 &&
            char.IsHighSurrogate(name[length - 1]))
        {
            length--;
        }

        return $"{name[..length]}_{hash}";
    }
}
