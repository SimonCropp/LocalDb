static class ExceptionBuilder
{
    public static Exception WrapLocalDbFailure(string name, string directory, Exception exception)
    {
        var message = $"""
            Failed to setup a LocalDB instance.
            {nameof(name)}: {name}
            {nameof(directory)}: {directory}:
            
            To cleanup perform the following actions:
             * Execute 'sqllocaldb stop {name}'
             * Execute 'sqllocaldb delete {name}'
             * Delete the directory {directory}'
            """;
        return new(message, exception);
    }

    // A failed create can leave a half started sqlservr, so the cleanup stops the instance for
    // both operations. errorLog, the tail of the instance's error log, goes last: it is the
    // longest part and the cleanup steps should not be buried under it
    public static Exception RetryFailure(string operation, string name, int result, int attempts, string? errorLog)
    {
        var message = $"""
            Failed to {operation} LocalDB instance after {attempts} attempts.
            {nameof(name)}: {name}
            HRESULT: {StartRetry.ToHex(result)}
            {KnownCause(errorLog)}
            To cleanup perform the following actions:
             * Execute 'sqllocaldb stop {name} -k'
             * Execute 'sqllocaldb delete {name}'
             * Delete the instance data directory
            """;
        if (errorLog is null)
        {
            return new(message);
        }

        return new($"""
            {message}

            {errorLog}
            """);
    }

    // The error log names the failure, but in terms that do not say what to do about it. Returns
    // an explanation, ending in a blank line, for a failure with a known fix, else an empty line
    static string KnownCause(string? errorLog)
    {
        // "Cannot use file ... because it was originally formatted with sector size 4096 and is now
        // on a volume with sector size 8192". SQL Server does not support a physical sector size
        // over 4 KB, which some NVMe drives and cloud VMs (including CI runners) report
        if (errorLog is not null &&
            errorLog.Contains("Error: 5178,"))
        {
            return """

                Cause: SQL Server error 5178. The volume holding the instance reports a physical sector size over 4 KB, which SQL Server does not support.
                To fix, either:
                 * Set the registry value ForcedPhysicalSectorSizeInBytes (REG_MULTI_SZ) to '* 4095' under HKLM\SYSTEM\CurrentControlSet\Services\stornvme\Parameters\Device, then reboot.
                   See https://learn.microsoft.com/troubleshoot/sql/database-engine/database-file-operations/troubleshoot-os-4kb-disk-sector-size
                 * Or put the LocalDB instance directory (%LOCALAPPDATA%\Microsoft\Microsoft SQL Server Local DB\Instances) and the data directory (LocalDBData) on a volume with 4 KB sectors.

                """;
        }

        return string.Empty;
    }
}