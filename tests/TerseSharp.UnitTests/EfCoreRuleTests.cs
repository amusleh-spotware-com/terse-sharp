using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class EfCoreRuleTests
{
    private const string Usings = "using System; using System.Collections.Generic; using System.Linq; using System.Linq.Expressions; using System.Threading; using System.Threading.Tasks; using App; using Microsoft.EntityFrameworkCore; using Microsoft.EntityFrameworkCore.ChangeTracking; using Microsoft.EntityFrameworkCore.Diagnostics; using Microsoft.EntityFrameworkCore.Metadata.Builders; using Microsoft.EntityFrameworkCore.Migrations; using Microsoft.Extensions.DependencyInjection;\n";

    private const string Untranslated = " has no SQL translation, so the query throws when it runs";

    private const string PerQuery = "set the filter in OnModelCreating and read the value from a property of the DbContext, which EF Core evaluates per query";

    private const string Joined = "b.Property(o => o.Tags).HasConversion(v => string.Join(\",\", v), v => v.Split(',', StringSplitOptions.None).ToList()";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.EfCore) { Others = [EfCoreStubs.Core, EfCoreStubs.Entities, EfCoreStubs.SqlServer] };

    [Theory]
    [InlineData("sealed class Config(int tenant) : IEntityTypeConfiguration<Order> { public void Configure(EntityTypeBuilder<Order> b) => b.HasQueryFilter(o => o.Tenant == tenant); }", "tenant", PerQuery)]
    [InlineData("sealed class Config : IEntityTypeConfiguration<Order> { readonly int tenant; public Config(int tenant) => this.tenant = tenant; public void Configure(EntityTypeBuilder<Order> b) => b.HasQueryFilter(o => o.Tenant == tenant); }", "tenant", PerQuery)]
    [InlineData("sealed class Store(int tenant) : Shop { int Current => tenant; protected override void OnModelCreating(ModelBuilder model) { var mine = Current; model.Entity<Order>().HasQueryFilter(o => o.Tenant == mine); } }", "mine", "read Current inside the filter instead of mine")]
    public void Findings_ForAQueryFilterThatKeepsAValue_SayWhereToReadIt(string source, string value, string fix) =>
        AssertFinding(source, "the query filter keeps the value " + value + " had when the model was first built, for every later context", fix);

    [Theory]
    [InlineData("sealed class Store : Shop { readonly int tenant; public Store(int tenant) => this.tenant = tenant; protected override void OnModelCreating(ModelBuilder model) => model.Entity<Order>().HasQueryFilter(o => o.Tenant == tenant); }")]
    [InlineData("sealed class Store(int tenant) : Shop { protected override void OnModelCreating(ModelBuilder model) => model.Entity<Order>().HasQueryFilter(o => o.Tenant == tenant); }")]
    [InlineData("sealed class Store : Shop { protected override void OnModelCreating(ModelBuilder model) { var open = 3; model.Entity<Order>().HasQueryFilter(o => o.Tenant == open); } }")]
    [InlineData("sealed class Store : Shop { protected override void OnModelCreating(ModelBuilder model) { const int open = 3; model.Entity<Order>().HasQueryFilter(o => o.Tenant == open); } }")]
    [InlineData("sealed class Config : IEntityTypeConfiguration<Order> { readonly int open = 3; public void Configure(EntityTypeBuilder<Order> b) => b.HasQueryFilter(o => o.Tenant == open); }")]
    [InlineData("sealed class Config(Func<int> tenant) : IEntityTypeConfiguration<Order> { public void Configure(EntityTypeBuilder<Order> b) => b.HasQueryFilter(o => o.Tenant == tenant()); }")]
    [InlineData("static class Ambient { public static int Tenant { get; set; } } sealed class Config : IEntityTypeConfiguration<Order> { public void Configure(EntityTypeBuilder<Order> b) => b.HasQueryFilter(o => o.Tenant == Ambient.Tenant); }")]
    public void Findings_ForAQueryFilterReadPerQuery_AreNone(string source) => AssertSilent(source);

    [Fact]
    public void Findings_ForAQueryFilterWithAnOwnModelCacheKey_AreNone() => Assert.Empty(
        (Probe with { Others = [.. Probe.Others, EfCoreStubs.CacheKey] }).Measured(Usings + "sealed class Config(int tenant) : IEntityTypeConfiguration<Order> { public void Configure(EntityTypeBuilder<Order> b) => b.HasQueryFilter(o => o.Tenant == tenant); }\n"));

    [Theory]
    [InlineData("sealed class Store : Shop { public override int SaveChanges() { Console.Beep(); return base.SaveChanges(); } }", "Store overrides SaveChanges and not SaveChangesAsync, so an asynchronous save skips this code", "override SaveChangesAsync as well and share the work in one method")]
    [InlineData("sealed class Audit : SaveChangesInterceptor { public override int SavingChanges(DbContextEventData data, int result) => result + 1; }", "Audit overrides SavingChanges and not SavingChangesAsync, so an asynchronous save skips this code", "override SavingChangesAsync as well and share the work in one method")]
    [InlineData("sealed class Audit : SaveChangesInterceptor { public override ValueTask<int> SavingChangesAsync(DbContextEventData data, int result, CancellationToken token = default) => new(result + 1); }", "Audit overrides SavingChangesAsync and not SavingChanges, so a synchronous save skips this code", "override SavingChanges as well and share the work in one method")]
    public void Findings_ForHalfOfASavePair_NameTheOther(string source, string measured, string fix) => AssertFinding(source, measured, fix);

    [Theory]
    [InlineData("sealed class Store : Shop { public override int SaveChanges() { Console.Beep(); return base.SaveChanges(); } public override Task<int> SaveChangesAsync(CancellationToken token = default) { Console.Beep(); return base.SaveChangesAsync(token); } }")]
    [InlineData("sealed class Store : Shop { public override Task<int> SaveChangesAsync(CancellationToken token = default) { Console.Beep(); return base.SaveChangesAsync(token); } }")]
    [InlineData("sealed class Store : Shop { public override int SaveChanges() => throw new NotSupportedException(); }")]
    [InlineData("sealed class Store : Shop { public override int SaveChanges() => base.SaveChanges(true); }")]
    [InlineData("abstract class Book { public virtual int SaveChanges() => 0; } sealed class Notes : Book { public override int SaveChanges() { Console.Beep(); return 1; } }")]
    public void Findings_ForAWholeSavePair_AreNone(string source) => AssertSilent(source);

    [Fact]
    public void Judge_ForHalfOfASavePairInATestProject_LeavesItAlone()
    {
        using var workspace = new AdhocWorkspace();
        var tests = workspace.AddProject("Sample.Tests", LanguageNames.CSharp).AddMetadataReference(MetadataReference.CreateFromFile(typeof(FactAttribute).Assembly.Location));
        var tree = CSharpSyntaxTree.ParseText("sealed class CompetingInsert : SaveChangesInterceptor { public override int SavingChanges(DbContextEventData data, int result) => result + 1; }", cancellationToken: TestContext.Current.CancellationToken);
        var insert = tree.GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
        var context = new RuleContext(PolicySettings.Parse("""{"policy":{}}"""), null);
        var rule = Assert.Single(EfSavePairs.Rules);

        Assert.Single(rule.Judge(insert, context));
        Assert.Empty(rule.Judge(insert, context with { Project = tests }));
    }

    [Theory]
    [InlineData("void Run(Shop db) { using var change = db.Database.BeginTransaction(); db.SaveChanges(); }", "after the last write: change.Commit()")]
    [InlineData("async Task Run(Shop db) { await using var change = await db.Database.BeginTransactionAsync(); await db.SaveChangesAsync(); }", "after the last write: await change.CommitAsync()")]
    [InlineData("void Run(Shop db) { using var change = db.Database.BeginTransaction(); try { db.SaveChanges(); } catch (InvalidOperationException) { change.Rollback(); throw; } }", "after the last write: change.Commit()")]
    public void Findings_ForATransactionWithoutACommit_NameIt(string member, string fix) =>
        AssertFinding(Class(member), "change is never committed, so the writes of this method are rolled back when it is disposed", fix);

    [Theory]
    [InlineData("void Run(Shop db) { using var change = db.Database.BeginTransaction(); db.SaveChanges(); change.Commit(); }")]
    [InlineData("void Run(Shop db) { using var change = db.Database.BeginTransaction(); db.SaveChanges(); change.Rollback(); }")]
    [InlineData("int Run(Shop db) { using var change = db.Database.BeginTransaction(); return db.Orders.Count(); }")]
    [InlineData("void End(IDisposable change) { } void Run(Shop db) { var change = db.Database.BeginTransaction(); db.SaveChanges(); End(change); }")]
    [InlineData("IDisposable Run(Shop db) { db.SaveChanges(); return db.Database.BeginTransaction(); }")]
    [InlineData("void Run(System.Data.Common.DbConnection db, Shop shop) { using var change = db.BeginTransaction(); shop.SaveChanges(); }")]
    public void Findings_ForATransactionThatEndsOnPurpose_AreNone(string member) => AssertSilent(Class(member));

    [Theory]
    [InlineData("object Run(Shop db, string name) => db.Orders.FromSql($\"SELECT * FROM Orders WHERE Name = '{name}'\");", "name sits inside quotes, so the database reads the parameter name as text and never gets the value", "drop the quotes and write {name}")]
    [InlineData("object Run(Shop db, string name) => db.Orders.FromSql($\"SELECT * FROM Orders WHERE Name LIKE '%{name}%' AND Id > 3\");", "name sits inside quotes, so the database reads the parameter name as text and never gets the value", "drop the quotes and write {\"%\" + name + \"%\"}")]
    [InlineData("object Run(Shop db, List<int> ids) => db.Database.ExecuteSql($\"DELETE FROM Orders WHERE Id IN ({ids})\");", "IN (...) gets ids as one parameter, not as a list", "filter in LINQ, where ids.Contains(row.Id) becomes a list the database reads")]
    [InlineData("object Run(Shop db, string column) => db.Database.SqlQuery<int>($\"SELECT Id FROM Orders ORDER BY {column} DESC\");", "ORDER BY column sorts by a parameter, which is the same for every row", "write the column name into the SQL text, one text per allowed column, or sort in LINQ with OrderBy")]
    public void Findings_ForAValueTheSqlTextMisplaces_SayHowToSendIt(string member, string measured, string fix) => AssertFinding(Class(member), measured, fix);

    [Theory]
    [InlineData("object Run(Shop db, string name) => db.Orders.FromSql($\"SELECT * FROM Orders WHERE Kind = 'a' AND Name = {name} AND Town = 'b'\");")]
    [InlineData("object Run(Shop db, string name) => db.Orders.FromSql($\"SELECT * FROM Orders -- the shop's own\\nWHERE Name = {name}\");")]
    [InlineData("object Run(Shop db, string name) => db.Orders.FromSql($\"SELECT * /* it's */ FROM Orders WHERE Name = {name}\");")]
    [InlineData("object Run(Shop db, string name) => db.Orders.FromSql($\"SELECT * FROM Orders WHERE Note = 'it''s' AND Name = {name}\");")]
    [InlineData("object Run(Shop db, int id, string name) => db.Orders.FromSql($\"SELECT * FROM Orders WHERE Id IN ({id}) OR Name IN ({name})\");")]
    [InlineData("object Run(Shop db, int id) => db.Orders.FromSql($\"SELECT * FROM Orders ORDER BY CASE WHEN Id = {id} THEN 0 ELSE 1 END\");")]
    [InlineData("object Run(Shop db, int count) => db.Orders.FromSql($\"SELECT * FROM Orders ORDER BY Id LIMIT {count}\");")]
    [InlineData("object Run(Shop db, int near) => db.Orders.FromSql($\"SELECT * FROM Orders ORDER BY {near} - Id\");")]
    [InlineData("void ExecuteSql(FormattableString text) { } void Run(string name) => ExecuteSql($\"it is '{name}'\");")]
    public void Findings_ForAValueSentAsAParameter_AreNone(string member) => AssertSilent(Class(member));

    [Theory]
    [InlineData("b.Property(o => o.Stock).HasDefaultValue(5);", "Stock cannot be saved as 0, the database stores 5 instead", "add .HasSentinel(5) and start the property at 5")]
    [InlineData("b.Property(o => o.Price).HasDefaultValue(1.5m);", "Price cannot be saved as 0, the database stores 1.5m instead", "add .HasSentinel(1.5m) and start the property at 1.5m")]
    [InlineData(Joined + ");", "Tags is a mutable List<string> with a converter and no comparer, so an added item is not saved", "pass a ValueComparer<List<string>> that compares and copies the items beside the converter")]
    [InlineData("b.Property(o => o.Price).HasColumnType(\"decimal\");", "the column type \"decimal\" has no size, so SQL Server keeps no digit after the point", "HasColumnType(\"decimal(18,2)\"), with the digits the values need")]
    public void Findings_ForAPropertyThatLosesValues_NameTheMissingCall(string statement, string measured, string fix) => AssertFinding(Model(statement), measured, fix);

    [Theory]
    [InlineData("b.Property(o => o.Stock).HasDefaultValue(0);")]
    [InlineData("b.Property(o => o.Stock).HasDefaultValue(5).HasSentinel(-1);")]
    [InlineData("b.Property(o => o.Stock).ValueGeneratedNever().HasDefaultValue(5);")]
    [InlineData("b.Property(o => o.Rank).HasDefaultValue(5);")]
    [InlineData("b.Property(o => o.Size).HasDefaultValue(5);")]
    [InlineData("b.Property(o => o.Paid).HasDefaultValue(true);")]
    [InlineData("b.Property(o => o.Name).HasDefaultValue(\"a\");")]
    [InlineData("var stock = b.Property(o => o.Stock).HasDefaultValue(5); stock.HasSentinel(-1);")]
    [InlineData(Joined + ", new ValueComparer<List<string>>());")]
    [InlineData(Joined + ").Metadata.SetValueComparer(null!);")]
    [InlineData("var tags = " + Joined + "); tags.Metadata.SetValueComparer(null!);")]
    [InlineData("b.Property(o => o.Codes).HasConversion(v => string.Join(\",\", v), v => v.Split(',', StringSplitOptions.None));")]
    [InlineData("b.Property(o => o.Name).HasConversion(v => v.Trim(), v => v);")]
    [InlineData("b.Property(o => o.Price).HasColumnType(\"decimal(18,4)\");")]
    [InlineData("b.Property(o => o.Price).HasColumnType(\"decimal\").HasPrecision(18, 4);")]
    public void Findings_ForAPropertyThatKeepsItsValues_AreNone(string statement) => AssertSilent(Model(statement));

    [Fact]
    public void Findings_ForABoolDefaultBeforeSentinels_OfferTheOlderForm()
    {
        var older = Probe with { Others = [EfCoreStubs.Core.Replace(EfCoreStubs.Sentinel, "", StringComparison.Ordinal), EfCoreStubs.Entities] };
        var finding = Assert.Single(older.Findings(Usings + Model("b.Property(o => o.Paid).HasDefaultValue(true);")));

        Assert.Equal(("Paid cannot be saved as false, the database stores true instead", "make the property nullable, or start it at true and add .ValueGeneratedNever()"), (finding.Measured, finding.Fix));
    }

    [Fact]
    public void Findings_ForADecimalWithoutASize_DependOnTheProvider()
    {
        var postgres = Probe with { Others = [.. Probe.Others, EfCoreStubs.Npgsql] };

        Assert.Empty(postgres.Measured(Usings + Model("b.Property(o => o.Price).HasColumnType(\"decimal\");")));
    }

    [Fact]
    public void Findings_ForAGeneratedModelSnapshot_AreNone() =>
        Assert.Empty(Probe.Measured("// <auto-generated />\n" + Usings + Model("b.Property(o => o.Stock).HasDefaultValue(5);")));

    [Fact]
    public void Findings_ForADecimalColumnAttribute_NameTheSize() => AssertFinding(
        "sealed class Bill { [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = \"decimal\")] public decimal Sum { get; set; } }",
        "the column type \"decimal\" has no size, so SQL Server keeps no digit after the point",
        "TypeName = \"decimal(18,2)\", with the digits the values need");

    [Theory]
    [InlineData("sealed class Bill { [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = \"decimal\"), Precision(18, 4)] public decimal Sum { get; set; } }")]
    [InlineData("sealed class Bill { [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = \"decimal(18,4)\")] public decimal Sum { get; set; } }")]
    public void Findings_ForASizedColumnAttribute_AreNone(string source) => AssertSilent(source);

    [Theory]
    [InlineData("object Run(Shop db) => db.Orders.Where(o => o.Made.ToString(\"yyyy\") == \"2026\");", "o.Made.ToString(\"yyyy\")" + Untranslated, "compare the value itself, for example with a range, and format it after the query")]
    [InlineData("object Run(Shop db) => db.Orders.OrderBy(o => string.Format(\"{0}-a\", o.Id));", "string.Format(\"{0}-a\", o.Id)" + Untranslated, "compare the columns themselves, and format the text after the query")]
    [InlineData("object Run(Shop db) { var open = db.Orders.Where(o => o.Id > 3); return open.Count(o => o.Name.Split(',', StringSplitOptions.None).Length > 2); }", "o.Name.Split(',', StringSplitOptions.None)" + Untranslated, "store the parts as rows, or ask the whole text with Contains")]
    [InlineData("object Run(Shop db) => db.Orders.Where(o => o.Lines.Any(l => char.IsDigit(l.Name[0])));", "char.IsDigit(l.Name[0])" + Untranslated, "test the character after the query, or store the answer in a column")]
    [InlineData("object Run(Shop db) => from o in db.Orders where o.Made.ToString(\"yyyy\") == \"2026\" select o;", "o.Made.ToString(\"yyyy\")" + Untranslated, "compare the value itself, for example with a range, and format it after the query")]
    [InlineData("object Run(Shop db) => db.Orders.DistinctBy(o => o.Name);", "DistinctBy" + Untranslated, "group by the key and take one row: GroupBy(...).Select(group => group.First())")]
    [InlineData("object Run(Shop db) => db.Orders.OrderBy(o => o.Id).TakeWhile(o => o.Id < 9);", "TakeWhile" + Untranslated, "state the condition with Where, or sort and use Take or Skip")]
    [InlineData("object Run(Shop db) => db.Orders.Select(o => new OrderRow(o.Id, o.Name)).Where(r => r.Name == \"a\");", "Where reads members of OrderRow after its constructor built it, which has no SQL translation", "call Where on the entity before Select, or fill the row with an initializer: new OrderRow { ... }")]
    public void Findings_ForAQueryNoProviderTranslates_SayWhatToAsk(string member, string measured, string fix) => AssertFinding(Class(member), measured, fix);

    [Theory]
    [InlineData("object Run(Shop db, DateTime day) => db.Orders.Where(o => o.Name == day.ToString(\"yyyy\"));")]
    [InlineData("object Run(Shop db, List<DateTime> days) => days.Select(day => db.Orders.Where(o => o.Name == day.ToString(\"yyyy\")));")]
    [InlineData("object Run(Shop db, List<string> names) => db.Orders.Where(o => names.Any(n => n.Split(',', StringSplitOptions.None).Length > 2));")]
    [InlineData("object Run(Shop db) => db.Orders.Where(o => o.Id.ToString() == \"4\");")]
    [InlineData("object Run(Shop db) => db.Orders.Select(o => o.Made.ToString(\"yyyy\"));")]
    [InlineData("object Run(Shop db) => db.Orders.AsEnumerable().Where(o => o.Made.ToString(\"yyyy\") == \"2026\");")]
    [InlineData("object Run(IQueryable<Order> orders) => orders.Where(o => o.Made.ToString(\"yyyy\") == \"2026\");")]
    [InlineData("object Run(List<Order> orders) => orders.DistinctBy(o => o.Name);")]
    [InlineData("object Run(Shop db) => db.Orders.AsEnumerable().DistinctBy(o => o.Name);")]
    [InlineData("object Run(Shop db) => db.Orders.Select(o => new OrderView { Id = o.Id, Name = o.Name }).Where(r => r.Name == \"a\");")]
    [InlineData("object Run(Shop db) => db.Orders.Select(o => new OrderView(o.Id) { Name = o.Name }).Where(r => r.Name == \"a\");")]
    [InlineData("object Run(Shop db) => db.Orders.Select(o => new { o.Id, o.Name }).Where(r => r.Name == \"a\");")]
    [InlineData("object Run(Shop db) => db.Orders.Where(o => o.Name == \"a\").Select(o => new OrderRow(o.Id, o.Name));")]
    [InlineData("object Run(Shop db) => db.Orders.Select(o => new OrderRow(o.Id, o.Name)).AsEnumerable().Where(r => r.Name == \"a\");")]
    public void Findings_ForAQueryTheDatabaseRuns_AreNone(string member) => AssertSilent(Class(member));

    [Theory]
    [InlineData("object Run(Shop db, Func<Order, bool> test) => db.Orders.Where(test);", "Where gets test as a delegate, so every row of db.Orders is read into memory first", "declare test as Expression<Func<Order, bool>>")]
    [InlineData("static bool IsLate(Order order) => order.Id > 3; object Run(Shop db) => db.Orders.Count(IsLate);", "Count gets IsLate as a delegate, so every row of db.Orders is read into memory first", "write the test as a lambda the database can run instead of passing the method IsLate")]
    [InlineData("object Run(Shop db) { IEnumerable<Order> orders = db.Orders; return orders.First(o => o.Id == 3); }", "orders is an IEnumerable<Order>, so First filters in memory after the database sent every row", "declare orders as IQueryable<Order>")]
    [InlineData("object Run(Shop db, string column) => db.Orders.OrderBy(o => column);", "OrderBy sorts by column, which is the same for every row", "name the column: o => EF.Property<object>(o, column)")]
    [InlineData("object Run(Shop db) => db.Orders.OrderBy(_ => 1).Skip(5);", "OrderBy sorts by 1, which is the same for every row", "sort by a column of the row, or drop the call")]
    [InlineData("object Run(Shop db) => db.Orders.Where(o => o.Lines == null);", "o.Lines is a collection navigation, which is never null in the database", "drop the test, it is always false; ask !o.Lines.Any() only if you want the rows without any")]
    [InlineData("object Run(Shop db) => db.Orders.Where(o => o.Lines == null || o.Lines.Any(l => l.Name == \"a\"));", "o.Lines is a collection navigation, which is never null in the database", "drop the test, it is always false; ask !o.Lines.Any() only if you want the rows without any")]
    [InlineData("async Task<object> Run(Shop db) => await db.Orders.FirstAsync(o => o.Lines != null);", "o.Lines is a collection navigation, which is never null in the database", "drop the test, or ask o.Lines.Any()")]
    public void Findings_ForAQueryThatAsksTheWrongThing_SayWhatToAsk(string member, string measured, string fix) => AssertFinding(Class(member), measured, fix);

    [Theory]
    [InlineData("object Run(Shop db, Expression<Func<Order, bool>> test) => db.Orders.Where(test);")]
    [InlineData("object Run(List<Order> orders, Func<Order, bool> test) => orders.Where(test);")]
    [InlineData("object Run(Shop db, Func<Order, bool> test) => db.Orders.AsEnumerable().Where(test);")]
    [InlineData("object Run(Shop db) { IEnumerable<Order> orders = db.Orders.AsEnumerable(); return orders.First(o => o.Id == 3); }")]
    [InlineData("static bool IsLate(Order order) => order.Id > 3; object Run(Shop db) { IEnumerable<Order> orders = db.Orders; return orders.First(o => IsLate(o)); }")]
    [InlineData("object Run(Shop db) { var orders = db.Orders; return orders.First(o => o.Id == 3); }")]
    [InlineData("object Run(Shop db, string column) => db.Orders.OrderBy(o => EF.Property<object>(o, column));")]
    [InlineData("object Run(Shop db) => db.Orders.OrderBy(o => Guid.NewGuid());")]
    [InlineData("object Run(List<Order> orders, string column) => orders.OrderBy(o => column);")]
    [InlineData("object Run(Shop db) => db.Orders.Where(o => o.Name == null);")]
    [InlineData("object Run(Shop db) => db.Orders.Where(o => o.Tags == null);")]
    [InlineData("object Run(Shop db) => db.Orders.Where(o => o.Labels == null);")]
    [InlineData("object Run(List<Order> orders) => orders.Where(o => o.Lines == null);")]
    public void Findings_ForAQueryThatAsksTheRow_AreNone(string member) => AssertSilent(Class(member));

    [Fact]
    public void Findings_ForAPooledContextThatConfiguresItself_NameTheCall() => AssertFinding(
        "sealed class Store : Shop { protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlServer(\"a\"); } " + Class("void Run(IServiceCollection services) => services.AddDbContextPool<Store>(o => o.UseSqlServer(\"b\"));"),
        "Store sets its options in OnConfiguring, which throws for a pooled context",
        "move the options into the AddDbContextPool call and delete OnConfiguring");

    [Theory]
    [InlineData("void Run(IServiceCollection services) => services.AddDbContextPool<Shop>(o => o.UseSqlServer(\"b\"));")]
    [InlineData("sealed class Store : Shop { protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlServer(\"a\"); } void Run(IServiceCollection services) => services.AddDbContext<Store>(o => o.UseSqlServer(\"b\"));")]
    [InlineData("sealed class Store : Shop { protected override void OnConfiguring(DbContextOptionsBuilder options) { if (!options.IsConfigured) options.UseSqlServer(\"a\"); } } void Run(IServiceCollection services) => services.AddDbContextPool<Store>(o => o.UseSqlServer(\"b\"));")]
    [InlineData("sealed class Store : Shop { protected override void OnConfiguring(DbContextOptionsBuilder options) => base.OnConfiguring(options); } void Run(IServiceCollection services) => services.AddDbContextPool<Store>(o => o.UseSqlServer(\"b\"));")]
    public void Findings_ForAContextThatMayBePooled_AreNone(string member) => AssertSilent(Class(member));

    [Theory]
    [InlineData("public sealed class Bill { public Guid Id { get; set; } = Guid.NewGuid(); } sealed class Store : Shop { public DbSet<Bill> Bills { get; } = new(); }", "Bill.Id has a value before Add, so EF Core takes a new Bill found through a navigation for a stored row", "drop the initializer, EF Core fills a Guid key on Add; to keep it, map the key with ValueGeneratedNever()")]
    [InlineData("sealed class Store : Shop { protected override void OnConfiguring(DbContextOptionsBuilder options) => options.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning)); }", "PendingModelChangesWarning is silenced, so a model change without a migration reaches the database unseen", "drop the call and add the missing migration; a value that changes on every build, such as DateTime.Now in HasData, raises it too")]
    [InlineData("sealed class Next : Migration { protected override void Up(MigrationBuilder migrationBuilder) { migrationBuilder.DropColumn(name: \"Title\", table: \"Orders\"); migrationBuilder.AddColumn<string>(name: \"Name\", table: \"Orders\"); } protected override void Down(MigrationBuilder migrationBuilder) { migrationBuilder.DropColumn(name: \"Name\", table: \"Orders\"); migrationBuilder.AddColumn<string>(name: \"Title\", table: \"Orders\"); } }", "drops Orders.Title and adds Orders.Name of the same type, which deletes the stored values if this is a rename", "for a rename: migrationBuilder.RenameColumn(name: \"Title\", table: \"Orders\", newName: \"Name\")")]
    [InlineData("sealed class Next : Migration { protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.AlterColumn<string>(name: \"Name\", table: \"Orders\", type: \"nvarchar(50)\", oldType: \"nvarchar(max)\"); }", "Orders.Name shrinks from nvarchar(max) to nvarchar(50), so a stored value that does not fit is cut or stops the migration", "check or convert the stored values before this step, or keep nvarchar(max)")]
    [InlineData("sealed class Next : Migration { protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.AlterColumn<int>(name: \"Size\", table: \"Orders\", type: \"int\", oldType: \"bigint\"); }", "Orders.Size shrinks from bigint to int, so a stored value that does not fit is cut or stops the migration", "check or convert the stored values before this step, or keep bigint")]
    [InlineData("sealed class Next : Migration { protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.AlterColumn<string>(name: \"Name\", table: \"Orders\", type: \"character varying(50)\", maxLength: 50, oldType: \"text\"); }", "Orders.Name shrinks from text to character varying(50), so a stored value that does not fit is cut or stops the migration", "check or convert the stored values before this step, or keep text")]
    public void Findings_ForAModelChangeWorthALook_AreAdvice(string source, string measured, string fix)
    {
        AssertFinding(source, measured, fix);
        Assert.Equal(PolicyAction.Warn, Assert.Single(Probe.Findings(Usings + source)).Action);
    }

    [Theory]
    [InlineData("public sealed class Bill { public Guid Id { get; set; } = Guid.NewGuid(); }")]
    [InlineData("public sealed class Bill { public Guid Id { get; set; } public Guid Token { get; set; } = Guid.NewGuid(); } sealed class Store : Shop { public DbSet<Bill> Bills { get; } = new(); }")]
    [InlineData("public sealed class Bill { [System.ComponentModel.DataAnnotations.Schema.DatabaseGenerated(System.ComponentModel.DataAnnotations.Schema.DatabaseGeneratedOption.None)] public Guid Id { get; set; } = Guid.NewGuid(); } sealed class Store : Shop { public DbSet<Bill> Bills { get; } = new(); }")]
    [InlineData("public sealed class Bill { public Guid Id { get; set; } = Guid.NewGuid(); } sealed class Store : Shop { public DbSet<Bill> Bills { get; } = new(); protected override void OnModelCreating(ModelBuilder model) => model.Entity<Bill>().Property(b => b.Id).ValueGeneratedNever(); }")]
    [InlineData("sealed class Store : Shop { protected override void OnConfiguring(DbContextOptionsBuilder options) => options.ConfigureWarnings(w => w.Throw(RelationalEventId.PendingModelChangesWarning)); }")]
    [InlineData("sealed class Next : Migration { protected override void Up(MigrationBuilder migrationBuilder) { migrationBuilder.DropColumn(name: \"Title\", table: \"Orders\"); migrationBuilder.AddColumn<int>(name: \"Size\", table: \"Orders\"); } protected override void Down(MigrationBuilder migrationBuilder) { migrationBuilder.DropColumn(name: \"Size\", table: \"Orders\"); migrationBuilder.AddColumn<string>(name: \"Title\", table: \"Orders\"); } }")]
    [InlineData("sealed class Next : Migration { protected override void Up(MigrationBuilder migrationBuilder) { migrationBuilder.AddColumn<string>(name: \"Name\", table: \"Orders\"); migrationBuilder.Sql(\"UPDATE Orders SET Name = Title\"); migrationBuilder.DropColumn(name: \"Title\", table: \"Orders\"); } protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.AddColumn<string>(name: \"Title\", table: \"Orders\"); }")]
    [InlineData("sealed class Next : Migration { protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.AlterColumn<string>(name: \"Name\", table: \"Orders\", type: \"nvarchar(200)\", oldType: \"nvarchar(50)\"); protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.AlterColumn<string>(name: \"Name\", table: \"Orders\", type: \"nvarchar(50)\", oldType: \"nvarchar(200)\"); }")]
    public void Findings_ForAModelChangeThatKeepsTheRows_AreNone(string source) => AssertSilent(source);

    private static void AssertFinding(string source, string measured, string fix)
    {
        Assert.Empty(Probe.Errors(Usings + source));

        var finding = Assert.Single(Probe.Findings(Usings + source));

        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    private static void AssertSilent(string source)
    {
        Assert.Empty(Probe.Errors(Usings + source));
        Assert.Empty(Probe.Measured(Usings + source));
    }

    private static string Class(string member) => "public sealed class Sample { " + member + " }\n";

    private static string Model(string statement) => Class("void Run(EntityTypeBuilder<Order> b) { " + statement + " }");
}
