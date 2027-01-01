static class SqlBuilder
{
    public static string GetCreateOrMakeOnlineCommand(string name, string dataFile, string logFile)
    {
        var identifier = EscapeIdentifier(name);
        var createCommand = $"""
                             create database [{identifier}] on
                             (
                                 name = [{identifier}],
                                 filename = '{EscapeLiteral(dataFile)}'
                             ),
                             (
                                 filename = '{EscapeLiteral(logFile)}'
                             )
                             for attach;
                             """;

        return $"""
                if db_id(N'{EscapeLiteral(name)}') is null
                    begin
                {createCommand}
                    end;
                else
                    begin
                        alter database [{identifier}] set online;
                    end;
                alter database [{identifier}] set read_write;
                """;
    }

    // A name can come from the arguments of a test, so can contain any character that is valid in a file name
    static string EscapeIdentifier(string value) => value.Replace("]", "]]");

    static string EscapeLiteral(string value) => value.Replace("'", "''");

    public static string GetAttachTemplateCommand(string dataFile, string logFile) =>
        $"""
         if db_id(N'template') is null
         begin
             create database [template] on
             (
                 name = template,
                 filename = '{dataFile}'
             ),
             (
                 filename = '{logFile}'
             )
             for attach;
         end;
         """;

    public static string DetachTemplateCommand =
        """
        use master;
        alter database [template] set single_user with rollback immediate;
        execute sp_detach_db N'template', 'true';
        """;

    // Database-level settings applied to the template before detach. Persisted in the
    // .mdf/.ldf files, so every database attached from the template inherits them.
    //   auto_update_statistics off  - avoids background stats updates causing
    //                                 nondeterministic test timing.
    //   delayed_durability forced   - commits return without waiting for the log flush. Test
    //                                 databases are disposable, so crash durability of the
    //                                 last commits is worthless, while test workloads are
    //                                 thousands of tiny commits. Benchmark
    //                                 (DelayedDurabilityBenchmarks): autocommit inserts are
    //                                 ~40% faster and write ~70% less log I/O.
    //   page_verify none            - checksum makes the engine compute a checksum over every
    //                                 8KB page as it is written to disk, and re-verify it on
    //                                 read, to detect storage corrupting a page underneath it.
    //                                 These databases are rebuilt from the template and deleted
    //                                 with the run, so that signal is worth nothing. Benchmark
    //                                 (PageVerifyBenchmarks): a checkpoint-heavy insert is ~5%
    //                                 faster on average, and writes the same bytes either way -
    //                                 the saving is CPU, not I/O.
    //   query_store off             - on by default from SQL Server 2022. It keeps query, plan
    //                                 and runtime history across restarts, which nothing reads
    //                                 from a database that is deleted with the run. Left on,
    //                                 each clone writes Query Store's own tables about half a
    //                                 second after it is first opened, and every statement is
    //                                 tracked. Benchmark (QueryStoreBenchmarks): cloning and
    //                                 using a database is 6-10% faster, and statements that are
    //                                 each compiled once 5-16% faster. Those unprompted writes
    //                                 also move the log position that change detection such as
    //                                 Delta reads, with no write from a test.
    //   read_committed_snapshot on  - READ COMMITTED uses row versioning instead of
    //                                 shared locks, preventing S/X-lock deadlocks
    //                                 between parallel transactional tests
    //                                 against the same shared database.
    // read_committed_snapshot requires exclusive access to the database, so it uses
    // "with rollback immediate" to evict any sessions a buildTemplate/callback left
    // open (e.g. an SMO ServerConnection). Without it the statement blocks on those
    // sessions until the command timeout expires.
    // Note: auto_close cannot be fixed here — "create database ... for attach" resets it to the
    // model default (on), so a template-level setting never reaches the attached copies. See
    // OpenSharedDatabase, which turns it off for the one database that reopens repeatedly.
    public static string TemplateSettingsCommand =
        """
        alter database [template] set auto_update_statistics off;
        alter database [template] set delayed_durability = forced;
        alter database [template] set page_verify none;
        alter database [template] set query_store = off;
        alter database [template] set read_committed_snapshot on with rollback immediate;
        """;

    public static string DetachAndShrinkTemplateCommand =
        """
        use [template];
        dbcc shrinkfile(template);
        dbcc shrinkfile(template_log, 1);
        use master;
        alter database [template] set single_user with rollback immediate;
        execute sp_detach_db N'template', 'true';
        """;

    // The default trace and the system_health session write diagnostics for the life of the
    // instance into the directory LocalDB owns, which is never cleaned while the instance
    // exists. Measured across ~280 instances they account for 18% of the on-disk size, and
    // neither is of much use for a throwaway test instance. This is not a speed up:
    // both are written in the background rather than on the startup path, and disabling
    // them made no measurable difference to instance start time.
    // hkenginexesession, the other event session that writes here, is owned by the XTP
    // engine, is absent from sys.server_event_sessions, and cannot be altered.
    public static string GetOptimizeModelDbCommand(ushort size, ushort shutdownTimeout) =>
        $"""
         execute sp_configure 'show advanced options', 1;
         reconfigure;
         execute sp_configure 'user instance timeout', {shutdownTimeout};
         reconfigure;
         execute sp_configure 'default trace enabled', 0;
         reconfigure;

         if exists (select * from sys.dm_xe_sessions where name = 'system_health')
         begin
             alter event session system_health on server state = stop;
         end;

         if exists (select * from sys.server_event_sessions where name = 'system_health')
         begin
             alter event session system_health on server with (startup_state = off);
         end;

         -- begin-snippet: ShrinkModelDb
         use model;
         dbcc shrinkfile(modeldev, {size})
         -- end-snippet
         """;

    public static string GetCreateTemplateCommand(string dataFile, string logFile) =>
        $"""
         if db_id(N'template') is not null
         begin
           execute sp_detach_db N'template', 'true';
         end;
         create database template on
         (
             name = template,
             filename = '{dataFile}',
             fileGrowth = 100KB
         )
         log on
         (
             name = template_log,
             filename = '{logFile}',
             size = 512KB,
             filegrowth = 100KB
         );
         -- mixed_page_allocation on lets small objects share mixed extents instead of
         -- each index reserving a dedicated 64KB uniform extent. Test schemas are usually
         -- many small tables, so with the SQL Server default (off) most of the seeded
         -- template is empty extents. Setting this before the schema is built keeps the
         -- template (and therefore every per-test database cloned from it) far smaller:
         -- a representative 80-temporal-table schema drops from ~26MB to ~8MB.
         alter database template set mixed_page_allocation on;
         """;

    public static string BuildDeleteDbCommand(string dbName) =>
        $"""
         alter database [{EscapeIdentifier(dbName)}] set single_user with rollback immediate;
         drop database [{EscapeIdentifier(dbName)}];
         """;

    public static string GetTakeDbsOfflineCommand(string name) =>
        $"""
         if db_id(N'{EscapeLiteral(name)}') is not null
           alter database [{EscapeIdentifier(name)}] set offline with rollback immediate;
         """;
}
