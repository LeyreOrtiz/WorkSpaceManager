using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WorkSpaceManager.BookingService.Data;

namespace WorkSpaceManager.BookingService.IntegrationTests;

/// <summary>
/// Levanta la API real de BookingService en memoria (TestServer) con todo su
/// pipeline HTTP: routing, model binding, autorización, controladores, servicio y EF Core.
/// Solo se sustituyen las dependencias externas:
///   - SQL Server  -> EF Core InMemory (una base de datos por fábrica)
///   - Keycloak    -> esquema de autenticación de prueba que lee cabeceras
/// </summary>
public class BookingApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = $"booking-it-{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureLogging(l => l.SetMinimumLevel(LogLevel.Warning));

        builder.ConfigureTestServices(services =>
        {
            // Base de datos: quitar el registro de SQL Server y usar InMemory
            services.RemoveAll<DbContextOptions<BookingDbContext>>();
            services.RemoveAll<BookingDbContext>();
            services.AddDbContext<BookingDbContext>(o => o.UseInMemoryDatabase(_dbName));

            // Autenticación: el esquema de prueba pasa a ser el predeterminado
            services.AddAuthentication(o =>
                {
                    o.DefaultScheme = TestAuthHandler.Scheme;
                    o.DefaultAuthenticateScheme = TestAuthHandler.Scheme;
                    o.DefaultChallengeScheme = TestAuthHandler.Scheme;
                })
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.Scheme, _ => { });
        });
    }

    /// <summary>Cliente HTTP autenticado como un usuario de un tenant.</summary>
    public HttpClient CreateClientFor(Guid userId, Guid tenantId)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, userId.ToString());
        client.DefaultRequestHeaders.Add(TestAuthHandler.TenantHeader, tenantId.ToString());
        return client;
    }

    /// <summary>Acceso directo a la base de datos para preparar datos de prueba.</summary>
    public async Task SeedAsync(Action<BookingDbContext> seed)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        seed(db);
        await db.SaveChangesAsync();
    }
}

internal static class ServiceCollectionExtensions
{
    public static void RemoveAll<T>(this IServiceCollection services)
    {
        foreach (var d in services.Where(d => d.ServiceType == typeof(T)).ToList())
        {
            services.Remove(d);
        }
    }
}

/// <summary>
/// Sustituye a la validación de JWT de Keycloak. Si la petición trae las cabeceras
/// X-Test-User y X-Test-Tenant, crea las mismas claims que el token real
/// (sub y tenant_id); si no, la petición queda sin autenticar (401).
/// </summary>
public class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string Scheme = "Test";
    public const string UserHeader = "X-Test-User";
    public const string TenantHeader = "X-Test-Tenant";

    public TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger, UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UserHeader, out var user) ||
            !Request.Headers.TryGetValue(TenantHeader, out var tenant))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var claims = new[]
        {
            new Claim("sub", user.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.ToString()),
            new Claim("tenant_id", tenant.ToString()),
        };
        var identity = new ClaimsIdentity(claims, Scheme);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
