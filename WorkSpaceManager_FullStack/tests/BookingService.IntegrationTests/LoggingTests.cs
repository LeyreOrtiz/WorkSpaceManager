using System.Collections.Concurrent;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;
using Xunit;

namespace WorkSpaceManager.BookingService.IntegrationTests;

/// <summary>
/// Comprueba la dependencia nueva (Serilog.AspNetCore, WSM-46): que sustituye
/// al logging por defecto y que cada petición HTTP deja un evento estructurado.
/// </summary>
public class LoggingTests : IClassFixture<BookingApiFactory>
{
    private readonly BookingApiFactory _factory;

    public LoggingTests(BookingApiFactory factory) => _factory = factory;

    [Fact]
    public void Serilog_EsElProveedorDeLogs()
    {
        var loggerFactory = _factory.Services.GetRequiredService<ILoggerFactory>();

        Assert.IsType<SerilogLoggerFactory>(loggerFactory);
    }

    [Fact]
    public async Task CadaPeticion_GeneraUnEventoEstructurado()
    {
        var sink = new CollectingSink();
        using var factory = _factory.WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => s.AddSingleton<ILogEventSink>(sink)));

        await factory.CreateClient().GetAsync("/api/bookings/my-bookings");

        var evento = Assert.Single(sink.Events, EsLogDePeticion);
        Assert.Equal("\"/api/bookings/my-bookings\"", evento.Properties["RequestPath"].ToString());
        Assert.Equal("401", evento.Properties["StatusCode"].ToString());
        Assert.Equal("\"booking\"", evento.Properties["Service"].ToString());
        Assert.True(evento.Properties.ContainsKey("Elapsed"));
    }

    [Fact]
    public async Task Health_CorrectoNoSeRegistra()
    {
        var sink = new CollectingSink();
        using var factory = _factory.WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => s.AddSingleton<ILogEventSink>(sink)));

        await factory.CreateClient().GetAsync("/health");

        Assert.DoesNotContain(sink.Events, EsLogDePeticion);
    }

    private static bool EsLogDePeticion(LogEvent e) =>
        e.Properties.TryGetValue("SourceContext", out var source)
        && source.ToString() == "\"Serilog.AspNetCore.RequestLoggingMiddleware\"";

    private sealed class CollectingSink : ILogEventSink
    {
        public ConcurrentBag<LogEvent> Events { get; } = new();
        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}
