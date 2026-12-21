using Microsoft.AspNetCore.Identity;
using UserManagement.Api.Data;
using UserManagement.Api.Domain;
using UserManagement.Api.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddDatabase()
    .AddJwtAuthentication(builder.Configuration)
    .AddApplicationServices(builder.Configuration)
    .AddApiRateLimiting(builder.Configuration)
    .AddApiOpenApi();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseCors(ServiceCollectionExtensions.LocalFrontendCorsPolicy);
}
else
{
    app.UseHsts();
}

var enableSwagger = app.Environment.IsDevelopment()
    || app.Configuration.GetValue("EnableSwagger", false);

if (enableSwagger)
{
    app.MapOpenApi("/swagger/{documentName}/swagger.json");
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "User Management API v1");
        options.RoutePrefix = "swagger";
        options.DocumentTitle = "User Management API — Swagger UI";
    });
    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).ExcludeFromDescription();
app.MapControllers();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
    var seedDemoUsers = app.Environment.IsDevelopment()
        || app.Configuration.GetValue("SeedDemoUsers", false);

    await DbInitializer.InitializeAsync(db, hasher, seedDemoUsers);
}

app.Run();

public partial class Program;
