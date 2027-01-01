# SqlLocalDB Directory and Instance Name Resolution

The instance name is defined as:

snippet: GetInstanceName

That InstanceName is then used to derive the data directory. In order:

 * If `LocalDBData` environment variable exists then use `LocalDBData\InstanceName`.
 * Use `%Temp%\LocalDb\InstanceName`.

Instances that have not been written to for six hours are purged: the database files are deleted from the data directory, and the LocalDB instance and the directory LocalDB keeps for it are removed.

There is an explicit registration override that takes an instance name and a directory for that instance:


## For SQL:

snippet: ExplicitName


## For EntityFramework:

snippet: EfExplicitName


## AI sessions and git worktrees

A LocalDB instance belongs to the user of the machine, and not to the process or the checkout that started it. Two test runs that use the same instance name share the template, and the one that starts last can rebuild that template, or replace a database, while the other is using it. Two things are therefore added to the instance name, and to the last segment of the data directory:

 * A prefix of `chatbot_` when the tests are run by an AI CLI, for example Claude Code. So a person and an AI session can run the same tests at once.
 * A suffix of `_worktree_` and eight hexadecimal characters when the tests are run from a [linked git worktree](https://git-scm.com/docs/git-worktree). The characters are a hash of the path of the worktree, so each worktree has instances of its own, and the same tests can be run in several worktrees at once.

For example, `MyDbContext` becomes `chatbot_MyDbContext_worktree_1A2B3C4D` when run by an AI CLI in a linked worktree. Both apply to a name and a directory that are passed explicitly, as well as to those that are derived.

A worktree is found by looking for `.git` in the directory the test assembly is run from (`AppContext.BaseDirectory`), and then in each of its parents. Names are left as they are in the main checkout of a repository, in a submodule of it, on a build server that clones the repository, and where the output directory is outside the worktree. Two full clones of one repository also use the same names. To run the tests of two clones at once, give each a name of its own.

An instance that a deleted worktree leaves behind is purged in the same way as any other.

To use an instance from outside the tests, for example to connect to it from SQL Server Management Studio, take its name from `SqlInstance.ServerName`. In a snapshot, remove what was added so that the snapshot is the same everywhere. The [module initializer of the NUnit example](/pages/ef-nunit-usage.md#initialize) shows how with [Verify](https://github.com/VerifyTests/Verify).


## The LocalDB instance directory

As well as the data directory above, LocalDB keeps a directory of its own for each instance at `%LocalAppData%\Microsoft\Microsoft SQL Server Local DB\Instances\InstanceName`. It holds the system databases (`master`, `model`, `msdb` and `tempdb`), the error logs, and the extended event files.

That location is owned by LocalDB and cannot be changed. It is derived from the local application data folder, the API that creates an instance takes no path, and the `LocalDBData` environment variable does not apply to it.

Deleting an instance reclaims the system databases but leaves the logs and event files behind, so purging an instance removes both the instance and this directory.

The per run purge above only sees instances that still have a data directory. Once that directory is gone, cleared with the temp directory or by the purge itself, nothing under the data root points at the instance and it can no longer be found that way. To catch these, this directory is also swept.

LocalDB instances are shared by everything on the machine that uses LocalDB, and nothing in an instance records what created it. So a marker file is written into the directory of each instance this library starts, and the sweep only ever reclaims marked instances. An instance created by anything else has no marker and is never removed. A marked instance is reclaimed once it has no data directory, is not running, and has been untouched for a threshold defaulting to 30 days. Configurable via the `LocalDBInstanceCleanupDays` environment variable, or `LocalDbSettings.InstanceCleanupThreshold`; set it to zero to disable the sweep.

Instances that predate marking cannot be told apart from instances belonging to anything else. They get a single best effort pass, once per machine, which removes directories left behind by already deleted instances and orphaned instances that still carry the shrunk `model.mdf` this library leaves behind. Anything else is left alone, since there is no way to tell it apart from an instance belonging to something else, and is left for `SqlLocalDB.exe delete` to remove by hand. That the pass has run is recorded under `%LocalAppData%\LocalDb`.


## Virus scanning exclusions

Both directories hold database files that are written to constantly while tests run: template files are copied for every database built, and instances are created, attached, and detached throughout a run. Real time virus scanning of that activity is a well known drag on SQL Server performance, so on development and build machines consider excluding both:

snippet: Set-LocalDb-AV-Exclusions.ps1

Adding an exclusion needs elevation, so the script raises a UAC prompt if it is not already running as administrator. The paths are resolved before elevating, since elevation can switch to an account with a different profile.

Note that excluding a path is a trade off against the protection it provides, and on a managed machine it is usually controlled by policy rather than being the developer's decision.


### In CI

Hosted agents need nothing. GitHub hosted runners and Azure Pipelines Microsoft hosted agents are built from the same [images](https://github.com/actions/runner-images), and that build [turns off real time monitoring](https://github.com/actions/runner-images/blob/main/images/windows/scripts/build/Configure-WindowsDefender.ps1) along with behavior monitoring, script scanning and scheduled scans. There is nothing left to exclude from.

Self hosted agents are worth excluding, as part of provisioning the machine rather than as a build step. Two things differ from running the script on a developer machine:

 * The agent usually runs as a service account with no interactive desktop, so the UAC prompt cannot be raised. Run the script from an already elevated shell.
 * The directories belong to the profile of the account the agent runs as. When provisioning from a different account, pass them explicitly:

```ps1
.\Set-LocalDb-AV-Exclusions.ps1 `
    -dataRoot 'C:\Users\svc-agent\AppData\Local\Temp\LocalDb' `
    -instanceRoot 'C:\Users\svc-agent\AppData\Local\Microsoft\Microsoft SQL Server Local DB\Instances'
```


## Disks with sectors over 4 KB

SQL Server supports disks with a physical sector size of 512 bytes or 4 KB, and [no released version supports more](https://learn.microsoft.com/troubleshoot/sql/database-engine/database-file-operations/troubleshoot-os-4kb-disk-sector-size). Some NVMe disks report 8 KB or more. On one of those, LocalDB fails to start, or fails to create or open a database, with one of:

 * Error 5178: `Cannot use file ... because it was originally formatted with sector size 4096 and is now on a volume with sector size 8192`.
 * Error 5179: `Cannot use file ..., because it is on a volume with sector size 8192`.
 * Error 5173, after `There have been 256 misaligned log IOs which required falling back to synchronous IO`.
 * Error 945 on `mssqlsystemresource`, when only the LocalDB install directory is on such a disk.

To confirm, run `fsutil fsinfo sectorinfo C:` from an elevated prompt, and take the larger of `PhysicalBytesPerSectorForAtomicity` and `PhysicalBytesPerSectorForPerformance`.

On a machine that can be restarted, use the registry value that Microsoft's article above describes.


### On GitHub hosted runners

Some hosted Windows runners have a `C:` drive that reports 8 KB. Most report 4 KB, so the same build can fail on one run and pass on the next. [The problem is reported](https://github.com/actions/runner-images/issues/15621) for the `windows-2022` image.

The registry value takes effect after a restart, which a job cannot do to its own runner. Instead, put the files on a virtual disk, which reports 4 KB whatever disk it is stored on. Four directories have to move, since SQL Server checks the disk of every file it opens:

 * The LocalDB install directory.
 * The [instance directory](#the-localdb-instance-directory).
 * The data directory.
 * The temp directory, if any test creates or attaches a database there.

The script below moves all four. Save it in the repository, and run it in a step before the first one that uses LocalDB:

```yml
- name: Put LocalDB files on a 4 KB sector volume
  shell: pwsh
  run: ./Move-LocalDb-To-4KB-Volume.ps1
```

The steps after it get the data and temp directories from the `LocalDBData`, `TEMP` and `TMP` environment variables, so a step that sets one of those itself moves that directory back. The [build of this repository](/.github/workflows/build.yml) runs the same script.

snippet: Move-LocalDb-To-4KB-Volume.ps1


## Building using Azure machines

When using azure hosted machines for build agents, it makes sense to use the agent temp directory as defined by the `AGENT_TEMPDIRECTORY` environment variable. The reason for this is that the temp directory is located on a secondary drive. However this drive has some strange permissions that will cause run time errors, usually manifesting as a SqlException with `Could not open new database...`. To work around this run the following script at machine startup:

snippet: Set-D-Drive-Permissions.ps1


# Database Name Resolution

A design goal is to have an isolated database per test. To facilitate this the `SqlInstance.Build` method has a convention based approach. It contains the following parameters:

 * `testFile`: defaults to the full path of the source file that contains the caller via [CallerFilePathAttribute](https://docs.microsoft.com/en-us/dotnet/api/system.runtime.compilerservices.callerfilepathattribute).
 * `memberName`: defaults to the method name of the caller to the method via [CallerMemberName](https://docs.microsoft.com/en-us/dotnet/api/system.runtime.compilerservices.callermembername).
 * `databaseSuffix`: an optional parameter to further uniquely a database name when the `testFile` and `memberName` are not sufficient. For example when using parameterized tests.

The convention signature is as follows:

snippet: ConventionBuildSignature

With these parameters the database name is the derived as follows:

snippet: DeriveName


## Test framework base classes

The `LocalDbTestBase` classes for MSTest, NUnit, TUnit and xUnit do not use the convention above. They derive the name from the full name of the test class, the name of the test, and any arguments of the test. For example `TheNamespace.TheTests_TheTest_argument1 argument2`. A name that is longer than SQL Server allows is shortened, and ends with a hash of the whole name to keep it unique.


## Explicit name

If full control over the database name is required, there is an overload that takes an explicit name:

snippet: ExplicitBuildSignature

Which can be used as follows:


### For SQL:

snippet: WithDbName


### For EntityFramework:

snippet: EfWithDbName