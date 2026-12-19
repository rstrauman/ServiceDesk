using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using ServiceDesk.IntegrationTests.Http;

namespace ServiceDesk.IntegrationTests.Identity;

/// <summary>
/// The real Program (Development) over HTTPS on the Identity test database, with the real Data Protection key
/// store (D-050), a fixed client IP and every log line captured. The login rate limit is raised unless a test sets
/// it. Optional: a fake clock, a counting password hasher, and a log of Identity's database commands.
/// </summary>
internal sealed class AuthHostFactory(
    IdentityDatabase database,
    Dictionary<string, string?>? settings = null,
    TimeProvider? time = null,
    HasherCalls? hasherCalls = null,
    DbCommandLog? commands = null)
    : WebApplicationFactory<Program>
{
    public static readonly IPAddress ClientIp = IPAddress.Parse("203.0.113.7");

    public static readonly Uri BaseAddress = new("https://localhost");

    public CapturingLoggerProvider Logs { get; } = new();

    public HttpClient CreateRawClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = BaseAddress, AllowAutoRedirect = false, HandleCookies = false });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:ServiceDesk"] = database.ConnectionString,
            ["RateLimiting:auth-login:PermitLimit"] = "1000",
            ["Logging:LogLevel:Default"] = "Debug",
        };
        foreach (var (key, value) in settings ?? [])
        {
            values[key] = value;
        }

        builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(values));
        builder.ConfigureLogging(l => l.AddProvider(Logs).SetMinimumLevel(LogLevel.Debug));
        builder.ConfigureTestServices(services =>
        {
            services.AddTransient<IStartupFilter, FixedClientIp>();
            if (time is not null)
            {
                services.AddSingleton(time);
            }

            if (hasherCalls is not null)
            {
                CountingPasswordHasher.Replace(services, hasherCalls);
            }

            commands?.AddTo(services);
        });
    }

    /// <summary>TestServer leaves the remote address empty; the audit log records it (SECURITY §3).</summary>
    private sealed class FixedClientIp : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = ClientIp;
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}

/// <summary>What the password hasher was asked to do: the length of each password it verified or hashed.</summary>
internal sealed class HasherCalls
{
    public ConcurrentQueue<int> Verified { get; } = new();

    public ConcurrentQueue<int> Hashed { get; } = new();
}

/// <summary>
/// Wraps Identity's <see cref="PasswordHasher{TUser}"/> and records each call. Identity's user type is internal to
/// the module, so the hasher is found by its open generic service type and replaced by reflection.
/// </summary>
internal sealed class CountingPasswordHasher<TUser>(HasherCalls calls, IOptions<PasswordHasherOptions> options) : IPasswordHasher<TUser>
    where TUser : class
{
    private readonly PasswordHasher<TUser> _inner = new(options);

    public string HashPassword(TUser user, string password)
    {
        calls.Hashed.Enqueue(password.Length);
        return _inner.HashPassword(user, password);
    }

    public PasswordVerificationResult VerifyHashedPassword(TUser user, string hashedPassword, string providedPassword)
    {
        calls.Verified.Enqueue(providedPassword.Length);
        return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
    }
}

internal static class CountingPasswordHasher
{
    public static void Replace(IServiceCollection services, HasherCalls calls)
    {
        var existing = services.Single(d => d.ServiceType.IsGenericType && d.ServiceType.GetGenericTypeDefinition() == typeof(IPasswordHasher<>));
        var userType = existing.ServiceType.GetGenericArguments()[0];
        services.Remove(existing);
        services.AddSingleton(calls);
        services.AddScoped(existing.ServiceType, typeof(CountingPasswordHasher<>).MakeGenericType(userType));
    }
}

/// <summary>
/// A browser's cookie jar for one origin, kept by hand so tests can read every <c>Set-Cookie</c> and replay old
/// values. Unsafe requests carry the <c>XSRF-TOKEN</c> cookie in <c>X-XSRF-TOKEN</c>, as Angular does.
/// </summary>
internal sealed class Browser(HttpClient client)
{
    public const string SessionCookie = "__Host-sd-session";

    private readonly Dictionary<string, string> _cookies = new(StringComparer.Ordinal);

    public HttpClient Client { get; } = client;

    public IReadOnlyDictionary<string, string> Cookies => _cookies;

    public string? XsrfToken => _cookies.GetValueOrDefault(XsrfTokens.RequestCookieName);

    public string? Session => _cookies.GetValueOrDefault(SessionCookie);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path);

    /// <param name="xsrf">The token to send; the current <c>XSRF-TOKEN</c> cookie when null.</param>
    public Task<HttpResponseMessage> PostAsync(string path, object? body = null, string? xsrf = null) =>
        SendAsync(HttpMethod.Post, path, body, xsrf ?? XsrfToken);

    /// <summary>Gets an anonymous XSRF token pair, as the SPA's bootstrap <c>/me</c> call does.</summary>
    public async Task<Browser> StartAsync()
    {
        using var response = await GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.NotNull(XsrfToken);
        return this;
    }

    public Task<HttpResponseMessage> LoginAsync(string email, string? password, bool rememberMe = false) =>
        PostAsync("/api/auth/login", new { email, password, rememberMe });

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null, string? xsrf = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (_cookies.Count > 0)
        {
            request.Headers.Add(HeaderNames.Cookie, string.Join("; ", _cookies.Select(c => $"{c.Key}={c.Value}")));
        }

        if (xsrf is not null)
        {
            request.Headers.Add(XsrfTokens.HeaderName, xsrf);
        }

        if (body is not null)
        {
            // Buffered, so it has a Content-Length as a browser's request does.
            request.Content = new StringContent(JsonSerializer.Serialize(body, JsonSerializerOptions.Web), Encoding.UTF8, "application/json");
        }

        var response = await Client.SendAsync(request, Ct);
        Store(response);
        return response;
    }

    /// <summary>Puts a cookie back, e.g. a session cookie the server has since cleared.</summary>
    public void SetCookie(string name, string value) => _cookies[name] = value;

    public static IReadOnlyList<SetCookieHeaderValue> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues(HeaderNames.SetCookie, out var values) ? [.. SetCookieHeaderValue.ParseList([.. values])] : [];

    private void Store(HttpResponseMessage response)
    {
        foreach (var cookie in SetCookies(response))
        {
            var name = cookie.Name.ToString();
            if (cookie.Expires is { } expires && expires < DateTimeOffset.UnixEpoch.AddYears(1) || cookie.Value.Length == 0)
            {
                _cookies.Remove(name);
            }
            else
            {
                _cookies[name] = cookie.Value.ToString();
            }
        }
    }
}
