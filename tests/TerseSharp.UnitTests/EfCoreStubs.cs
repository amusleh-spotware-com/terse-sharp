namespace TerseSharp.UnitTests;

internal static class EfCoreStubs
{
    public const string Sentinel = "public PropertyBuilder<TProperty> HasSentinel(TProperty sentinel) => this;";

    public const string Npgsql = "namespace Microsoft.EntityFrameworkCore; public static class NpgsqlDbContextOptionsBuilderExtensions { }";

    public const string CacheKey = "namespace App; public sealed class TenantModelCacheKeyFactory { }";

    public const string SqlServer = "namespace Microsoft.EntityFrameworkCore; public static class SqlServerDbContextOptionsExtensions { public static DbContextOptionsBuilder UseSqlServer(this DbContextOptionsBuilder options, string text) => options; }";

    public const string Entities = """
        using System; using System.Collections.Generic; using Microsoft.EntityFrameworkCore;
        namespace App;
        public sealed class Line { public int Id { get; set; } public string Name { get; set; } = ""; }
        public sealed class Label { public string Text { get; set; } = ""; }
        public sealed class Order
        {
            private int? size;
            public int Id { get; set; }
            public string Name { get; set; } = "";
            public int Tenant { get; set; }
            public int Stock { get; set; }
            public int? Rank { get; set; }
            public int Size { get => size ?? 5; set => size = value; }
            public bool Paid { get; set; }
            public decimal Price { get; set; }
            public DateTime Made { get; set; }
            public List<string> Tags { get; set; } = [];
            public string[] Codes { get; set; } = [];
            public List<Label> Labels { get; set; } = [];
            public List<Line> Lines { get; set; } = [];
        }
        public sealed record OrderRow(int Id, string Name);
        public sealed class OrderView { public OrderView() { } public OrderView(int id) => Id = id; public int Id { get; set; } public string Name { get; set; } = ""; }
        public class Shop : DbContext { public DbSet<Order> Orders { get; } = new(); public DbSet<Line> Lines { get; } = new(); }
        """;

    public const string Core = """
        using System; using System.Collections; using System.Collections.Generic; using System.Linq; using System.Linq.Expressions; using System.Threading; using System.Threading.Tasks;
        namespace Microsoft.EntityFrameworkCore
        {
            using Infrastructure; using Metadata.Builders;
            public class DbContext : IDisposable
            {
                public DatabaseFacade Database { get; } = new();
                public virtual int SaveChanges() => SaveChanges(true);
                public virtual int SaveChanges(bool accept) => 0;
                public virtual Task<int> SaveChangesAsync(CancellationToken token = default) => Task.FromResult(0);
                protected virtual void OnConfiguring(DbContextOptionsBuilder options) { }
                protected virtual void OnModelCreating(ModelBuilder model) { }
                public void Dispose() { }
            }
            public class DbSet<T> : IQueryable<T>
            {
                public Type ElementType => typeof(T);
                public Expression Expression => throw new NotSupportedException();
                public IQueryProvider Provider => throw new NotSupportedException();
                public IEnumerator<T> GetEnumerator() => throw new NotSupportedException();
                IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
            }
            public class DbContextOptionsBuilder { public bool IsConfigured => false; public DbContextOptionsBuilder ConfigureWarnings(Action<WarningsConfigurationBuilder> set) => this; }
            public class ModelBuilder { public EntityTypeBuilder<T> Entity<T>() where T : class => new(); public ModelBuilder Entity<T>(Action<EntityTypeBuilder<T>> build) where T : class => this; }
            public interface IEntityTypeConfiguration<T> where T : class { void Configure(EntityTypeBuilder<T> builder); }
            public sealed class PrecisionAttribute(int precision, int scale) : Attribute { public int Precision => precision; public int Scale => scale; }
            public static class EF { public static T Property<T>(object row, string name) => throw new NotSupportedException(); }
            public static class EntityFrameworkQueryableExtensions { public static Task<T> FirstAsync<T>(this IQueryable<T> source, Expression<Func<T, bool>> test, CancellationToken token = default) => throw new NotSupportedException(); }
            public static class RelationalQueryableExtensions { public static IQueryable<T> FromSql<T>(this DbSet<T> source, FormattableString sql) => source; }
            public static class RelationalDatabaseFacadeExtensions { public static int ExecuteSql(this DatabaseFacade database, FormattableString sql) => 0; public static IQueryable<T> SqlQuery<T>(this DatabaseFacade database, FormattableString sql) => throw new NotSupportedException(); }
            public static class RelationalPropertyBuilderExtensions { public static PropertyBuilder<T> HasDefaultValue<T>(this PropertyBuilder<T> builder, object? value) => builder; public static PropertyBuilder<T> HasColumnType<T>(this PropertyBuilder<T> builder, string? type) => builder; }
        }
        namespace Microsoft.EntityFrameworkCore.Infrastructure
        {
            using Diagnostics; using Storage;
            public class DatabaseFacade { public IDbContextTransaction BeginTransaction() => throw new NotSupportedException(); public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken token = default) => throw new NotSupportedException(); }
            public class WarningsConfigurationBuilder { public WarningsConfigurationBuilder Ignore(params EventId[] events) => this; public WarningsConfigurationBuilder Throw(params EventId[] events) => this; }
        }
        namespace Microsoft.EntityFrameworkCore.Storage
        {
            public interface IDbContextTransaction : IDisposable, IAsyncDisposable { void Commit(); Task CommitAsync(CancellationToken token = default); void Rollback(); }
        }
        namespace Microsoft.EntityFrameworkCore.ChangeTracking
        {
            public class ValueComparer { }
            public class ValueComparer<T> : ValueComparer { }
        }
        namespace Microsoft.EntityFrameworkCore.Metadata.Builders
        {
            using ChangeTracking;
            public class EntityTypeBuilder<T> where T : class { public PropertyBuilder<TProperty> Property<TProperty>(Expression<Func<T, TProperty>> property) => new(); public EntityTypeBuilder<T> HasQueryFilter(Expression<Func<T, bool>> filter) => this; }
            public class PropertyMetadata { public void SetValueComparer(ValueComparer comparer) { } }
            public class PropertyBuilder<TProperty>
            {
                public PropertyMetadata Metadata { get; } = new();
                public PropertyBuilder<TProperty> HasSentinel(TProperty sentinel) => this;
                public PropertyBuilder<TProperty> ValueGeneratedNever() => this;
                public PropertyBuilder<TProperty> HasPrecision(int precision, int scale) => this;
                public PropertyBuilder<TProperty> HasConversion<TProvider>(Expression<Func<TProperty, TProvider>> to, Expression<Func<TProvider, TProperty>> from) => this;
                public PropertyBuilder<TProperty> HasConversion<TProvider>(Expression<Func<TProperty, TProvider>> to, Expression<Func<TProvider, TProperty>> from, ValueComparer comparer) => this;
            }
        }
        namespace Microsoft.EntityFrameworkCore.Diagnostics
        {
            public readonly record struct EventId(int Id);
            public static class RelationalEventId { public static readonly EventId PendingModelChangesWarning = new(1); }
            public class DbContextEventData { }
            public interface ISaveChangesInterceptor { }
            public abstract class SaveChangesInterceptor : ISaveChangesInterceptor { public virtual int SavingChanges(DbContextEventData data, int result) => result; public virtual ValueTask<int> SavingChangesAsync(DbContextEventData data, int result, CancellationToken token = default) => new(result); }
        }
        namespace Microsoft.EntityFrameworkCore.Migrations
        {
            public abstract class Migration { protected abstract void Up(MigrationBuilder migrationBuilder); protected virtual void Down(MigrationBuilder migrationBuilder) { } }
            public class MigrationBuilder { public void Sql(string sql) { } public void DropColumn(string name, string table) { } public void AddColumn<T>(string name, string table, string? type = null) { } public void AlterColumn<T>(string name, string table, string? type = null, int? maxLength = null, Type? oldClrType = null, string? oldType = null, int? oldMaxLength = null) { } }
        }
        namespace Microsoft.Extensions.DependencyInjection
        {
            public interface IServiceCollection { }
            public static class EntityFrameworkServiceCollectionExtensions { public static IServiceCollection AddDbContextPool<T>(this IServiceCollection services, Action<Microsoft.EntityFrameworkCore.DbContextOptionsBuilder> set) where T : Microsoft.EntityFrameworkCore.DbContext => services; public static IServiceCollection AddDbContext<T>(this IServiceCollection services, Action<Microsoft.EntityFrameworkCore.DbContextOptionsBuilder> set) where T : Microsoft.EntityFrameworkCore.DbContext => services; }
        }
        """;
}
