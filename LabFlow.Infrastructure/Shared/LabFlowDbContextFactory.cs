using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LabFlow.Infrastructure.Shared;

/// <summary>
/// Builds <see cref="LabFlowDbContext"/> for the dotnet-ef tool (migrations), without starting the API (which needs
/// Jwt:Key and other settings). Same provider and conventions as the application: Npgsql and snake_case names.
/// The connection string comes from the environment variable <c>LABFLOW_DESIGN_CONNECTION</c>; without it, the local
/// development database of docker-compose.yml and appsettings.json is used. Creating a migration does not connect;
/// only commands such as <c>dotnet ef database update</c> do.
/// </summary>
public sealed class LabFlowDbContextFactory : IDesignTimeDbContextFactory<LabFlowDbContext>
{
    public const string ConnectionVariable = "LABFLOW_DESIGN_CONNECTION";

    private const string LocalDevelopmentConnection =
        "Host=localhost;Port=5432;Database=labflow;Username=labflow;Password=labflow_dev";

    public LabFlowDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable(ConnectionVariable) is { Length: > 0 } value
            ? value
            : LocalDevelopmentConnection;

        var options = new DbContextOptionsBuilder<LabFlowDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options;
        return new LabFlowDbContext(options);
    }
}
