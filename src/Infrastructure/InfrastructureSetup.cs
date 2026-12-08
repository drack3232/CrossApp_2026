using Core.Abstractions;
using Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure;

public static class InfrastructureSetup
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, string connectionString, string contentRootPath)
    {
        var resolved = ResolveSqlitePath(connectionString, contentRootPath);

        services.AddDbContext<AppDbContext>(options => options.UseSqlite(resolved));
        services.AddScoped<IAsyncOrderStore, EfOrderStore>();
        return services;
    }

    public static void InitializeDatabase(this IServiceProvider services, bool seed)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.Migrate();

        if (seed)
        {
            var store = scope.ServiceProvider.GetRequiredService<IAsyncOrderStore>();
            DbSeeder.SeedAsync(db, store).GetAwaiter().GetResult();
        }
    }

    public static AppDbContext OpenSqlite(string databasePath)
    {
        var fullPath = Path.GetFullPath(databasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={fullPath}")
            .Options;

        var db = new AppDbContext(options);
        db.Database.Migrate();
        return db;
    }

    private static string ResolveSqlitePath(string connectionString, string contentRootPath)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString);
        if (!Path.IsPathRooted(builder.DataSource))
        {
            var fullPath = Path.Combine(contentRootPath, builder.DataSource);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            builder.DataSource = fullPath;
        }

        return builder.ConnectionString;
    }
}
