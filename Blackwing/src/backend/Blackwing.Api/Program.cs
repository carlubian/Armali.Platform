using Blackwing.Api.Configuration;
using Blackwing.Api.Features.Accounts;
using Blackwing.Api.Features.Auth;
using Blackwing.Api.Features.Images;
using Blackwing.Api.Features.Images.Storage;
using Blackwing.Api.Features.Launcher;
using Blackwing.Api.Features.Tags;
using Blackwing.Api.Platform.Api;
using Blackwing.Api.Platform.Health;
using Blackwing.Api.Platform.Observability;
using Blackwing.Api.Platform.Persistence;
using Blackwing.Api.Platform.Time;
using Scalar.AspNetCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.AddBlackwingLogging();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<AppTimeZone>();
builder.Services.AddBlackwingConfiguration(builder.Configuration);
builder.Services.AddBlackwingApiConventions();
builder.Services.AddBlackwingRateLimiting();
builder.Services.AddBlackwingPersistence(builder.Configuration);
builder.Services.AddBlackwingImageStorage();
builder.Services.AddBlackwingImages(builder.Configuration);
builder.Services.AddScoped<TagService>();
builder.Services.AddScoped<TagListingService>();
builder.Services.AddScoped<TagRemovalService>();
builder.Services.AddBlackwingHealthChecks();
builder.Services.AddBlackwingAuth(builder.Configuration);

var app = builder.Build();

await app.Services.MigrateBlackwingDatabaseAsync();
await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync();
}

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
