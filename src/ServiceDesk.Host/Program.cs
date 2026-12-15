using ServiceDesk.Configuration;
using ServiceDesk.Directory;
using ServiceDesk.Identity;
using ServiceDesk.Notifications;
using ServiceDesk.Ticketing;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services
    .AddIdentityModule(builder.Configuration)
    .AddDirectoryModule(builder.Configuration)
    .AddTicketingModule(builder.Configuration)
    .AddConfigurationModule(builder.Configuration)
    .AddNotificationsModule(builder.Configuration);

var app = builder.Build();

// Serves the built Angular app from wwwroot (ARCHITECTURE §3.1).
app.UseStaticFiles();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

var api = app.MapGroup("/api");
api.MapIdentityEndpoints();
api.MapDirectoryEndpoints();
api.MapTicketingEndpoints();
api.MapConfigurationEndpoints();
api.MapNotificationsEndpoints();

// Unknown API and OpenAPI paths are plain 404s, never the SPA. Every other
// non-file path falls back to index.html so client routes survive a reload.
app.MapFallback("/api/{**path}", () => Results.NotFound());
app.MapFallback("/openapi/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

app.Run();

/// <summary>Exposed for <c>WebApplicationFactory&lt;Program&gt;</c> in integration tests.</summary>
public partial class Program;
