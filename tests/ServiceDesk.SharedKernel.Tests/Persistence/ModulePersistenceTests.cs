using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.SharedKernel.Ids;
using ServiceDesk.SharedKernel.Outbox;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.SharedKernel.Tests.Persistence;

public sealed class ModulePersistenceTests
{
    [Theory]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Utc)]
    public void UtcDateTimeConverter_reads_every_value_back_as_UTC(DateTimeKind kind)
    {
        var converter = new UtcDateTimeConverter();
        var stored = new DateTime(2026, 12, 17, 8, 0, 0, kind);

        var read = (DateTime)converter.ConvertFromProvider(stored)!;

        Assert.Equal(DateTimeKind.Utc, read.Kind);
        Assert.Equal(stored.Ticks, read.Ticks);
    }

    [Fact]
    public void StronglyTypedIdConverter_round_trips_the_primitive_value()
    {
        var converter = new StronglyTypedIdConverter<UserId, Guid>();
        var id = new UserId(Guid.NewGuid());

        Assert.Equal(id.Value, converter.ConvertToProvider(id));
        Assert.Equal(id, converter.ConvertFromProvider(id.Value));
    }

    [Fact]
    public void AddModuleDbContext_registers_the_context_and_its_schema()
    {
        var services = new ServiceCollection().AddModuleDbContext<SampleDbContext>("sample");

        Assert.Equal(new ModuleDbContextRegistration(typeof(SampleDbContext), "sample"), Assert.Single(services, d => d.ServiceType == typeof(ModuleDbContextRegistration)).ImplementationInstance);
        Assert.Contains(services, d => d.ServiceType == typeof(SampleDbContext) && d.Lifetime == ServiceLifetime.Scoped);
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(OutboxRegistration));
    }

    [Fact]
    public void AddModuleDbContext_with_outbox_registers_it_for_dispatch()
    {
        var services = new ServiceCollection().AddModuleDbContext<SampleDbContext>("sample", useOutbox: true);

        Assert.Equal(new OutboxRegistration(typeof(SampleDbContext)), Assert.Single(services, d => d.ServiceType == typeof(OutboxRegistration)).ImplementationInstance);
    }

    [Fact]
    public void AddModuleDbContext_twice_for_the_same_context_throws()
    {
        var services = new ServiceCollection().AddModuleDbContext<SampleDbContext>("sample");

        Assert.Throws<InvalidOperationException>(() => services.AddModuleDbContext<SampleDbContext>("sample"));
    }

    [Fact]
    public void AddModuleDbContext_uses_the_Host_provider_for_the_schema()
    {
        var provider = new RecordingProvider();
        using var services = new ServiceCollection()
            .AddSingleton<IModuleDatabaseProvider>(provider)
            .AddModuleDbContext<SampleDbContext>("sample")
            .BuildServiceProvider();
        using var scope = services.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<SampleDbContext>();

        Assert.Equal("sample", db.Schema);
        Assert.Equal(["sample"], provider.Schemas);
    }

    private sealed class SampleDbContext(DbContextOptions<SampleDbContext> options) : ModuleDbContext(options, "sample")
    {
        protected override void ConfigureModel(ModelBuilder modelBuilder)
        {
        }
    }

    private sealed class RecordingProvider : IModuleDatabaseProvider
    {
        public List<string> Schemas { get; } = [];

        public void Configure(DbContextOptionsBuilder options, string schema) => Schemas.Add(schema);
    }
}
