using ServiceDesk.Host;
using ServiceDesk.Host.Files;
using ServiceDesk.Host.Http;
using ServiceDesk.Host.Outbox;
using ServiceDesk.Host.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddServiceDeskHttp();
builder.Services.AddOpenApi(o => o.AddSchemaTransformer<ProblemDetailsSchemaTransformer>());
builder.Services.AddOutboxDispatcher(builder.Configuration);
builder.Services.AddLocalFileStorage(builder.Configuration);
// Module DbContexts, then at startup: migrations (Development by default), then reference seeding.
builder.Services.AddServiceDeskDatabase(builder.Configuration);
builder.Services.AddServiceDeskModules(builder.Configuration);

var app = builder.Build();

// Fails here, before the host runs, if FileStorage:RootPath or the upload limits are unsafe (ARCHITECTURE §3.4).
app.ValidateLocalFileStorage();

// Fails here if Database or Seeding settings are invalid, or a module DbContext is registered wrongly.
app.ValidateServiceDeskDatabase();

// Fails here if a module's settings are unsafe: SMTP without TLS outside Development (D-047), or a misplaced
// or missing Identity secret (D-047, D-049).
app.ValidateServiceDeskModules();

// Also serves the built Angular app from wwwroot (ARCHITECTURE §3.1), before routing and authorization.
app.UseServiceDeskHttp();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGroup("/api").MapServiceDeskModules();

// Unknown API and OpenAPI paths are plain 404s, never the SPA. Every other
// non-file path falls back to index.html so client routes survive a reload.
app.MapFallback("/api/{**path}", () => Results.NotFound());
app.MapFallback("/openapi/{**path}", () => Results.NotFound());
// The SPA shell never needs a session: email links open it before sign-in (SECURITY §1).
app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();

/// <summary>Exposed for <c>WebApplicationFactory&lt;Program&gt;</c> in integration tests.</summary>
public partial class Program;
