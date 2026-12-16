using ServiceDesk.Configuration;
using ServiceDesk.Directory;
using ServiceDesk.Host.Files;
using ServiceDesk.Host.Http;
using ServiceDesk.Host.Outbox;
using ServiceDesk.Host.Seeding;
using ServiceDesk.Identity;
using ServiceDesk.Notifications;
using ServiceDesk.Ticketing;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddServiceDeskHttp();
builder.Services.AddOpenApi();
builder.Services.AddOutboxDispatcher(builder.Configuration);
builder.Services.AddLocalFileStorage(builder.Configuration);
builder.Services.AddReferenceSeeding(builder.Configuration);
builder.Services
    .AddIdentityModule(builder.Configuration)
    .AddDirectoryModule(builder.Configuration)
    .AddTicketingModule(builder.Configuration)
    .AddConfigurationModule(builder.Configuration)
    .AddNotificationsModule(builder.Configuration);

var app = builder.Build();

// Fails here, before the host runs, if FileStorage:RootPath or the upload limits are unsafe (ARCHITECTURE §3.4).
app.ValidateLocalFileStorage();

// Also serves the built Angular app from wwwroot (ARCHITECTURE §3.1), before routing and authorization.
app.UseServiceDeskHttp();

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
// The SPA shell never needs a session: email links open it before sign-in (SECURITY §1).
app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();

/// <summary>Exposed for <c>WebApplicationFactory&lt;Program&gt;</c> in integration tests.</summary>
public partial class Program;
