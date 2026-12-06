using Blackwing.Api.Configuration;
using Blackwing.Api.Features.Accounts;
using Blackwing.Api.Features.Auth;
using Blackwing.Api.Features.Images;
using Blackwing.Api.Features.Images.Storage;
using Blackwing.Api.Features.Launcher;
using Blackwing.Api.Features.Maintenance;
using Blackwing.Api.Features.Tags;
using Blackwing.Api.Platform.Api;
using Blackwing.Api.Platform.Health;
using Blackwing.Api.Platform.Observability;
using Blackwing.Api.Platform.Persistence;
using Blackwing.Api.Platform.Security;
using Blackwing.Api.Platform.Time;
using Scalar.AspNetCore;
using Serilog;

var maintenance = MaintenanceCommand.Parse(args, out var hostArgs, out var maintenanceError);
if (maintenanceError is not null)
{
    await Console.Error.WriteLineAsync($"{maintenanceError}{Environment.NewLine}{MaintenanceCommand.Usage}");
    Environment.ExitCode = 2;
    return;
}

var builder = WebApplication.CreateBuilder(hostArgs);

builder.AddBlackwingLogging();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<AppTimeZone>();
builder.Services.AddBlackwingConfiguration(builder.Configuration);
builder.Services.AddBlackwingApiConventions();
builder.Services.AddBlackwingForwardedHeaders();
builder.Services.AddBlackwingRateLimiting();
builder.Services.AddBlackwingPersistence(builder.Configuration);
builder.Services.AddBlackwingImageStorage();
builder.Services.AddBlackwingImages(builder.Configuration);
builder.Services.AddScoped<TagService>();
builder.Services.AddScoped<TagListingService>();
builder.Services.AddScoped<TagRemovalService>();
builder.Services.AddBlackwingMaintenance(builder.Configuration);
builder.Services.AddBlackwingHealthChecks();
builder.Services.AddBlackwingAuth(builder.Configuration);

var app = builder.Build();

if (maintenance is not null)
{
    // A one-off command next to the running backend: no migrations, seeding, or
    // hosted services (the host is never started).
    using var cancellation = new CancellationTokenSource();
    Console.CancelKeyPress += (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        cancellation.Cancel();
    };
    var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Blackwing.Maintenance");
    Environment.ExitCode = await maintenance.RunAsync(app.Services, logger, cancellation.Token);
    await app.DisposeAsync();
    return;
}

await app.Services.MigrateBlackwingDatabaseAsync();
await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync();
}

app.UseForwardedHeaders();
app.UseMiddleware<RequestCorrelationMiddleware>();
app.UseSerilogRequestLogging(options =>
    options.EnrichDiagnosticContext = (diagnostics, httpContext) => diagnostics.Set("TraceId", httpContext.TraceIdentifier));
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapBlackwingHealthChecks();
app.MapSessionEndpoints();
app.MapAccountEndpoints();
app.MapImageEndpoints();
app.MapTagEndpoints();
app.MapLauncherEndpoints();

if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
{
    app.MapOpenApi();
}

if (app.Environment.IsDevelopment())
{
    app.MapScalarApiReference();
}

await app.RunAsync();

public partial class Program;
