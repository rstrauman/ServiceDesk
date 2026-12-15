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

app.Run();

/// <summary>Exposed for <c>WebApplicationFactory&lt;Program&gt;</c> in integration tests.</summary>
public partial class Program;
