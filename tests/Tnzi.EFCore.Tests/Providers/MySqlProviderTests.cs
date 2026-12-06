namespace Tnzi.EFCore.Tests.Providers;

using Microsoft.EntityFrameworkCore.Infrastructure;
using MySql.Data.MySqlClient;
using Tnzi.EFCore.DocumentNumbering;
using Tnzi.EFCore.Options;
using Tnzi.EFCore.Providers;

/// <summary>
/// MySQL 经框架的配置路径（<see cref="DatabaseProviderFactory"/>）走 Oracle 的 <c>MySql.EntityFrameworkCore</c>（EF Core 10 线）。
/// </summary>
/// <remarks>
/// 没有 MySQL 服务器可连：连接串指向一个没有服务在听的端口。Oracle 的提供程序在配置期不探测服务器，
/// 所以配置与建模都应成功；一个在配置期连库的路径会在这里抛出。
/// </remarks>
public class MySqlProviderTests
{
    internal const string UnreachableServer = "Server=127.0.0.1;Port=1;Database=tnzi_model_only;Uid=root;Connect Timeout=2";

    [Fact]
    public void Configure_AppliesTheOracleProviderWithRetryAndTimeout_WithoutContactingTheServer()
    {
        var builder = new DbContextOptionsBuilder<TestDbContext>();

        DatabaseProviderFactory.Configure(
            builder,
            UnreachableServer,
            DatabaseProvider.MySql,
            new DbProviderConfigureOptions { EnableRetryOnFailure = true, MaxRetryCount = 3, CommandTimeout = 42 });

        using var context = new TestDbContext(builder.Options, new MockCurrentUser());
        Assert.Equal("MySql.EntityFrameworkCore", context.Database.ProviderName);
        Assert.Equal(42, context.Database.GetCommandTimeout());
        Assert.True(context.Database.CreateExecutionStrategy().RetriesOnFailure);
    }

    [Fact]
    public void Configure_WithoutOptions_LeavesTheProviderDefaults()
    {
        var builder = new DbContextOptionsBuilder();

        DatabaseProviderFactory.Configure(builder, UnreachableServer, DatabaseProvider.MySql);

        var relational = builder.Options.Extensions.OfType<RelationalOptionsExtension>().Single();
        Assert.Equal("MySql.EntityFrameworkCore", relational.GetType().Assembly.GetName().Name);
        Assert.Null(relational.CommandTimeout);
        Assert.Null(relational.ExecutionStrategyFactory);
    }

    [Fact]
    public void OnlyOracleInstalled_UsesTheOracleConfigurator()
    {
        var configurator = new SelectingMySqlConfigurator(oracle: true, pomelo: false);

        configurator.Configure(new DbContextOptionsBuilder(), "Server=x");

        Assert.Equal(1, configurator.Oracle.Calls);
        Assert.Equal(0, configurator.Pomelo.Calls);
    }

    [Fact]
    public void OnlyPomeloInstalled_UsesThePomeloConfigurator()
    {
        var configurator = new SelectingMySqlConfigurator(oracle: false, pomelo: true);

        configurator.Configure(new DbContextOptionsBuilder(), "Server=x");

        Assert.Equal(0, configurator.Oracle.Calls);
        Assert.Equal(1, configurator.Pomelo.Calls);
    }

    [Fact]
    public void NeitherInstalled_NamesThePackageToInstall()
    {
        var configurator = new SelectingMySqlConfigurator(oracle: false, pomelo: false);

        var ex = Assert.Throws<InvalidOperationException>(() => configurator.Configure(new DbContextOptionsBuilder(), "Server=x"));

        Assert.Contains("MySql.EntityFrameworkCore", ex.Message);
        Assert.Equal(0, configurator.Oracle.Calls + configurator.Pomelo.Calls);
    }

    [Fact]
    public void BothInstalled_RefusesToPickOne()
    {
        var configurator = new SelectingMySqlConfigurator(oracle: true, pomelo: true);

        var ex = Assert.Throws<InvalidOperationException>(() => configurator.Configure(new DbContextOptionsBuilder(), "Server=x"));

        Assert.Contains("MySql.EntityFrameworkCore", ex.Message);
        Assert.Contains("Pomelo.EntityFrameworkCore.MySql", ex.Message);
        Assert.Equal(0, configurator.Oracle.Calls + configurator.Pomelo.Calls);
    }

    /// <summary>
    /// <c>Connection Idle Timeout</c> 是 MySqlConnector（Pomelo 的驱动）的关键字；Oracle 提供程序底下的 MySql.Data
    /// 不认它，第一次打开连接就抛「Option not supported」。
    /// </summary>
    [Fact]
    public void PoolingOptions_UnderTheOracleProvider_ProduceAConnectionStringMySqlDataAccepts()
    {
        var pool = new ConnectionPoolOptions { MaxPoolSize = 50, MinPoolSize = 2, ConnectionTimeout = 5, CommandTimeout = 30, ConnectionIdleTimeout = 60 };

        var connectionString = ConnectionStringBuilder.ApplyPoolingOptions(UnreachableServer, pool, DatabaseProvider.MySql);

        var parsed = new MySqlConnectionStringBuilder(connectionString);
        Assert.Equal(50u, parsed.MaximumPoolSize);
        Assert.Equal(30u, parsed.DefaultCommandTimeout);
        Assert.DoesNotContain("Idle", connectionString, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Model_LongKeyIsNotAutoIncrement_AndGuidKeyIsText()
    {
        using var context = new TestDbContext(MySqlOptions<TestDbContext>(), new MockCurrentUser());

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("`Id` bigint NOT NULL,", TableOf(script, "TestEntitiesWithLongId"));
        Assert.DoesNotContain("AUTO_INCREMENT", TableOf(script, "TestEntitiesWithLongId"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("`Id` char(36) NOT NULL", TableOf(script, "TestEntitiesWithGuidId"));
    }

    private static DbContextOptions<TContext> MySqlOptions<TContext>() where TContext : DbContext
    {
        var builder = new DbContextOptionsBuilder<TContext>();
        DatabaseProviderFactory.Configure(builder, UnreachableServer, DatabaseProvider.MySql);
        return builder.Options;
    }

    private static string TableOf(string script, string table)
    {
        var start = script.IndexOf($"CREATE TABLE `{table}`", StringComparison.Ordinal);
        Assert.True(start >= 0, $"no CREATE TABLE for {table}");
        var body = script[start..];
        return body[..body.IndexOf(");", StringComparison.Ordinal)];
    }

    private sealed class RecordingConfigurator : IDatabaseProviderConfigurator
    {
        public int Calls { get; private set; }

        public DatabaseProvider Provider => DatabaseProvider.MySql;

        public void Configure(DbContextOptionsBuilder builder, string connectionString, DbProviderConfigureOptions? options = null)
            => Calls++;
    }

    private sealed class SelectingMySqlConfigurator : MySqlConfigurator
    {
        private readonly bool _oracle;
        private readonly bool _pomelo;

        public SelectingMySqlConfigurator(bool oracle, bool pomelo)
            : this(new RecordingConfigurator(), new RecordingConfigurator(), oracle, pomelo)
        {
        }

        private SelectingMySqlConfigurator(RecordingConfigurator oracleConfigurator, RecordingConfigurator pomeloConfigurator, bool oracle, bool pomelo)
            : base(oracleConfigurator, pomeloConfigurator)
        {
            Oracle = oracleConfigurator;
            Pomelo = pomeloConfigurator;
            _oracle = oracle;
            _pomelo = pomelo;
        }

        public RecordingConfigurator Oracle { get; }

        public RecordingConfigurator Pomelo { get; }

        protected override bool IsPackageInstalled(string assemblyName) => assemblyName switch
        {
            "MySql.EntityFrameworkCore" => _oracle,
            "Pomelo.EntityFrameworkCore.MySql" => _pomelo,
            _ => false,
        };
    }
}

/// <summary>
/// 设计期工厂（<c>dotnet ef</c>）配置 MySQL 走与运行期同一个配置器：同一提供程序，同样带上重试与命令超时；
/// 建出的模型按 MySQL 识别 provider。
/// </summary>
/// <remarks>
/// ★ 一个用例同时断言配置与建模：EF 的内部服务提供者按 options 形状进程级缓存，本测试项目再多几种形状就会撞
/// <c>ManyServiceProvidersCreatedWarning</c>（第 21 个起抛出），不为每条断言单开一种形状。
/// </remarks>
[Collection(DesignTimeStaticsCollection.Name)]
public class MySqlDesignTimeFactoryTests
{
    /// <summary>
    /// 配置：Oracle 提供程序、命令超时与重试策略。建模：Oracle 的提供程序同样丢掉 <c>HasFilter</c>（建出的是全局唯一索引），
    /// 按 provider 跳过宿主作用域索引的配置必须把它认成 MySQL。
    /// </summary>
    [Fact]
    public void DesignTimeFactory_ConfiguresTheOracleProviderWithRetryAndTimeout_AndTheModelIsMySql()
    {
        using var settings = new TemporaryAppSettings(new
        {
            MultiTenancy = new { Enabled = true },
            Database = new
            {
                DbContexts = new[]
                {
                    new
                    {
                        Name = "Default",
                        ConnectionString = MySqlProviderTests.UnreachableServer,
                        Provider = "MySql",
                        EnableRetryOnFailure = true,
                        MaxRetryCount = 2,
                        CommandTimeout = 17,
                    },
                },
            },
        });

        using var context = new DocumentSequenceMySqlDesignTimeFactory(settings.ConfigurationDirectory).CreateDbContext([]);

        Assert.Equal("MySql.EntityFrameworkCore", context.Database.ProviderName);
        Assert.Equal(17, context.Database.GetCommandTimeout());
        Assert.True(context.Database.CreateExecutionStrategy().RetriesOnFailure);

        var indexes = context.Model.FindEntityType(typeof(DocumentSequence))!.GetIndexes().ToList();
        Assert.DoesNotContain(indexes, i => i.GetDatabaseName() == "IX_DocumentSequence_Host_Scope");
        Assert.Contains(indexes, i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "Scope"]));
    }

    private sealed class DocumentSequenceMySqlDesignTimeFactory(string configurationDirectory)
        : DesignTimeDbContextFactoryBase<DocumentSequenceMySqlProbeDbContext>
    {
        protected override string? FindConfigurationPath() => configurationDirectory;

        protected override DocumentSequenceMySqlProbeDbContext CreateDbContextInstance(
            DbContextOptions<DocumentSequenceMySqlProbeDbContext> options, ICurrentUser currentUser)
            => new(options, currentUser, new MockCurrentTenant());
    }
}
