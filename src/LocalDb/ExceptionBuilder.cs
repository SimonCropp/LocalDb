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
        if (errorLog is null)
        {
            return string.Empty;
        }

        // "Cannot use file ... because it was originally formatted with sector size 4096 and is now
        // on a volume with sector size 8192". SQL Server does not support a physical sector size
        // over 4 KB, which some NVMe drives and cloud VMs (including CI runners) report. Moving only
        // the instance and data directories is not enough: the resource database, in the install
        // directory, then fails with error 945
        if (errorLog.Contains("Error: 5178,"))
        {
            return $"""

                    Cause: SQL Server error 5178. A volume holding LocalDB files reports a physical sector size over 4 KB, which SQL Server does not support.
                    To fix, either:
                    {sectorSizeRegistryFix}
                     * Or put all three of these directories on volumes with a sector size of 4 KB or less:
                        - the install directory (%ProgramFiles%\Microsoft SQL Server\<version>\LocalDB), which holds the resource database. Moving only the other two makes the start fail with error 945 on mssqlsystemresource instead.
                        - the instance directory (%LOCALAPPDATA%\Microsoft\Microsoft SQL Server Local DB\Instances)
                        - the data directory (LocalDBData)
                       LocalDB has no setting for the first two, so mount a volume at the install directory, and replace the instance directory with a junction.

                    """;
        }

        // "Database 'mssqlsystemresource' cannot be opened due to inaccessible files or insufficient
        // memory or disk space". The resource database ships in the install directory, and fails
        // this way when the instance and data directories are on a volume with 4 KB sectors but the
        // install directory is on one reporting more. Error 945 has other causes, so only the
        // resource database counts, and the explanation says how to confirm the sector size
        if (errorLog.Contains("Error: 945,") &&
            errorLog.Contains("Database 'mssqlsystemresource' cannot be opened"))
        {
            return $"""

                    Cause: SQL Server error 945 on the resource database (mssqlsystemresource), which ships in the LocalDB install directory (%ProgramFiles%\Microsoft SQL Server\<version>\LocalDB). This usually means the install directory is on a volume reporting a physical sector size over 4 KB, which SQL Server does not support, and only the instance and data directories have been moved off it.
                    To confirm, run 'fsutil fsinfo sectorinfo C:' from an elevated prompt, with the install directory's drive in place of C:, and check PhysicalBytesPerSectorForPerformance is over 4096.
                    To fix, either:
                    {sectorSizeRegistryFix}
                     * Or also put the install directory on a volume with a sector size of 4 KB or less. LocalDB has no setting for it, so mount a volume at the install directory.

                    """;
        }

        return string.Empty;
    }

    // Fixes a volume reporting a physical sector size over 4 KB without moving any files. Shared by
    // the explanations of the errors that causes
    const string sectorSizeRegistryFix = """
                                          * Set the registry value ForcedPhysicalSectorSizeInBytes (REG_MULTI_SZ) to '* 4095' under HKLM\SYSTEM\CurrentControlSet\Services\stornvme\Parameters\Device, then reboot.
                                            See https://learn.microsoft.com/troubleshoot/sql/database-engine/database-file-operations/troubleshoot-os-4kb-disk-sector-size
                                         """;
}
