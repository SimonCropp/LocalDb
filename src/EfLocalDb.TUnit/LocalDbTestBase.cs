namespace EfLocalDbTUnit;

public abstract partial class LocalDbTestBase<T> :
    ILocalDbTestBase
    where T : DbContext
{
    Phase phase = Phase.Arrange;
    static SqlInstance<T> sqlInstance = null!;
    T actData = null!;
    T arrangeData = null!;

    bool isSharedDb;
    bool isPooledDb;
    bool isNoDb;

    public static void Initialize(
        ConstructInstance<T>? constructInstance = null,
        TemplateFromContext<T>? buildTemplate = null,
        ushort templateSize = 10,
        Callback<T>? callback = null,
        DateTime? timestamp = null)
    {
        var callingAssembly = System.Reflection.Assembly.GetCallingAssembly();
        ReportTrxGuard.ThrowIfModuleInitializer("a [Before(HookType.Assembly)] method");
        ThrowIfInitialized();
        sqlInstance = new(
            buildTemplate: buildTemplate,
            constructInstance: builder =>
            {
                builder.EnableRecording();
                if (constructInstance == null)
                {
                    return BuildDbContext(builder);
                }

                return constructInstance(builder);
            },
            storage: GetStorage(callingAssembly),
            templateSize: templateSize,
            callback: callback,
            timestamp: timestamp);
    }

    [Before(Test)]
    public virtual Task SetUp()
    {
        if (sqlInstance == null)
        {
            throw new("Call LocalDbTestBase<T>.Initialize in a [ModuleInitializer] or in a static constructor.");
        }

        var context = TestContext.Current!;
        var testDetails = context.Metadata.TestDetails;
        var methodInfo = testDetails.ClassType
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .First(_ => _.Name == testDetails.MethodName && !_.IsGenericMethod);
        var mode = DbAttributeReader.Read<SharedDbAttribute, PooledDbAttribute, NewDbAttribute, NoDbAttribute>(methodInfo, testDetails.ClassType);
        isSharedDb = mode == DbMode.Shared;
        isPooledDb = mode == DbMode.Pooled;
        isNoDb = mode == DbMode.None;

        // AsyncLocal values must be set in the Before hook and propagated via AddAsyncLocalValues
        CombinationCallback.SetInstance(this);
        QueryFilter.Enable();
        Recording.Start();
        Recording.Pause();
        instance.Value = this;
        context.AddAsyncLocalValues();

        if (isNoDb)
        {
            // ActData is what resumes recording, and a [NoDb] test has none,
            // so resume here to still record other activity such as sent messages
            Recording.Resume();
            return Task.CompletedTask;
        }

        return Reset();
    }

    // Called before each combination. A [NoDb] test has nothing to reset, and can still use combinations.
    Task ILocalDbTestBase.Reset()
    {
        if (isNoDb)
        {
            return Task.CompletedTask;
        }

        return Reset();
    }

    public async Task Reset()
    {
        ThrowIfNoDb();
        phase = Phase.Arrange;
        var context = TestContext.Current!;
        var testDetails = context.Metadata.TestDetails;
        var type = testDetails.ClassType.FullName!;
        var member = GetMemberName(testDetails);
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if(Database != null)
        {
            // A pooled database is disposed, never deleted: disposing rolls the test's
            // transaction back and returns the lease to the pool.
            if (!isSharedDb && !isPooledDb)
            {
                await Database.Delete();
            }

            await Database.DisposeAsync();
        }

        if (isPooledDb)
        {
            Database = await sqlInstance.BuildPooled();
        }
        else if (isSharedDb)
        {
            Database = await sqlInstance.BuildShared();
        }
        else
        {
            Database = await sqlInstance.BuildForTest(type, member);
        }

        Database.NoTrackingContext.DisableRecording();
        arrangeData = Database.Context;
        arrangeData.DisableRecording();
        actData = Database.NewDbContext();

        if (isPooledDb)
        {
            await actData.Database.UseTransactionAsync(Database.Transaction);
        }
    }

    public static void Shutdown()
    {
        // ReSharper disable once ConditionalAccessQualifierIsNonNullableAccordingToAPIContract
        sqlInstance?.Cleanup();
        sqlInstance = null!;
    }

    static void ThrowIfInitialized()
    {
        if (sqlInstance != null)
        {
            throw new("Already initialized.");
        }
    }

    static T BuildDbContext(DbContextOptionsBuilder<T> builder)
    {
        var type = typeof(T);
        try
        {
            return (T)Activator.CreateInstance(type, builder.Options)!;
        }
        catch (Exception exception)
        {
            throw new($"Could not construct instance of T ({type.Name}). Either provide a constructInstance delegate or ensure T has a constructor that accepts DbContextOptions.", exception);
        }
    }

    static Storage GetStorage(Assembly callingAssembly) =>
        Storage.FromSuffix<T>($"{AttributeReader.GetSolutionName(callingAssembly)}_{AttributeReader.GetProjectName(callingAssembly)}");

    public SqlDatabase<T> Database { get; private set; } = null!;

    void ThrowIfNoDb()
    {
        if (isNoDb)
        {
            throw new("The test is marked [NoDb], so it has no database. Remove [NoDb] to use ActData, AssertData, or Reset.");
        }
    }

    public virtual T ArrangeData
    {
        get
        {
            // Code under test often takes a context it never uses in a [NoDb] test,
            // so return null rather than throw
            if (isNoDb)
            {
                return null!;
            }

            if (phase == Phase.Act)
            {
                throw new("Phase has already moved to Act. Check for a ActData usage in the preceding code.");
            }

            if (phase == Phase.Assert)
            {
                throw new("Phase has already moved to Assert. Check for a AssertData usage in the preceding code.");
            }

            return arrangeData;
        }
    }

    public virtual T ActData
    {
        get
        {
            ThrowIfNoDb();
            if (phase == Phase.Act)
            {
                return actData;
            }

            if (phase == Phase.Assert)
            {
                throw new("Phase has already moved to Assert. Check for a AssertData usage in the preceding code.");
            }

            Recording.Resume();
            phase = Phase.Act;
            arrangeData.Dispose();
            return actData;
        }
    }

    public virtual T AssertData
    {
        get
        {
            ThrowIfNoDb();
            if (phase == Phase.Assert)
            {
                return Database.NoTrackingContext;
            }

            phase = Phase.Assert;
            arrangeData.Dispose();
            actData.Dispose();

            QueryFilter.Disable();
            if (Recording.IsRecording())
            {
                Recording.Pause();
            }

            return Database.NoTrackingContext;
        }
    }

    static AsyncLocal<LocalDbTestBase<T>?> instance = new();

    public static LocalDbTestBase<T> Instance
    {
        get
        {
            var value = instance.Value;
            if (value == null)
            {
                throw new("No current value");
            }

            return value;
        }
    }

    static string GetMemberName(TestDetails testDetails)
    {
        var method = testDetails.TestName;
        var arguments = testDetails.TestMethodArguments;
        if (arguments.Length == 0)
        {
            return method;
        }

        var args = string.Join(
            ' ',
            arguments.Select(VerifierSettings.GetNameForParameter));
        return $"{method}_{args}";
    }

    [After(Test)]
    public virtual async Task TearDown()
    {
        // ReSharper disable ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract

        if (actData != null)
        {
            await actData.DisposeAsync();
        }

        if (Database != null)
        {
            if (!isSharedDb && !isPooledDb && BuildServerDetector.Detected)
            {
                LocalDbLogging.LogIfVerbose($"Purging {Database.Name}");
                await Database.Delete();
            }
            else
            {
                await Database.DisposeAsync();
            }
        }

        // ReSharper restore ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        instance.Value = null;
    }
}
