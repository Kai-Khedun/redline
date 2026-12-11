using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;

namespace Redline.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Name of the connection string in configuration (ConnectionStrings:Redline, env ConnectionStrings__Redline).</summary>
    public const string ConnectionStringName = "Redline";

    public static IServiceCollection AddRedlineInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<RedlineDbContext>(options => Configure(options, connectionString));
        return services;
    }

    /// <summary>Shared Npgsql options, so the API, the seeder and the tests build the context the same way.</summary>
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(typeof(RedlineDbContext).Assembly.FullName));

    public static RedlineDbContext CreateContext(string connectionString)
    {
        var builder = new DbContextOptionsBuilder<RedlineDbContext>();
        Configure(builder, connectionString);
        return new RedlineDbContext(builder.Options);
    }
}

/// <summary>Lets `dotnet ef migrations add` build the context without starting the API.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<RedlineDbContext>
{
    public RedlineDbContext CreateDbContext(string[] args)
    {
        string connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Redline")
            ?? "Host=localhost;Port=5432;Database=redline;Username=redline;Password=redline_dev";
        return DependencyInjection.CreateContext(connectionString);
    }
}
