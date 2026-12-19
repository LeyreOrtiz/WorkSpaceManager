using System.Net;
using System.Net.Http.Json;
using WorkSpaceManager.Shared.Common;
using WorkSpaceManager.Shared.DTOs;
using WorkSpaceManager.Shared.Models;
using Xunit;

namespace WorkSpaceManager.BookingService.IntegrationTests;

/// <summary>
/// Pruebas de integración de la API de reservas: peticiones HTTP reales contra
/// la aplicación completa, sin SQL Server ni Keycloak.
/// </summary>
public class BookingsApiTests : IClassFixture<BookingApiFactory>
{
    private readonly BookingApiFactory _factory;
    private static readonly Guid TenantA = Guid.NewGuid();
    private static readonly Guid TenantB = Guid.NewGuid();

    public BookingsApiTests(BookingApiFactory factory) => _factory = factory;

    private async Task<Guid> SeedDeskAsync(Guid tenantId)
    {
        var building = new Building { TenantId = tenantId, Name = "Sede central" };
        var floor = new Floor { TenantId = tenantId, BuildingId = building.Id, Building = building, Name = "Planta 1", FloorNumber = 1 };
        var desk = new Desk { TenantId = tenantId, FloorId = floor.Id, Floor = floor, DeskNumber = $"D-{Random.Shared.Next(100, 999)}" };
        await _factory.SeedAsync(db =>
        {
            db.Buildings.Add(building);
            db.Floors.Add(floor);
            db.Desks.Add(desk);
        });
        return desk.Id;
    }

    private static CreateBookingRequest NewBooking(Guid deskId, int start = 9, int end = 11) => new()
    {
        DeskId = deskId,
        BookingDate = DateTime.UtcNow.Date.AddDays(2),
        StartTime = TimeSpan.FromHours(start),
        EndTime = TimeSpan.FromHours(end),
        Purpose = "Prueba de integración"
    };

    [Fact]
    public async Task Health_DevuelveHealthy()
    {
        var response = await _factory.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task MisReservas_SinAutenticar_Devuelve401()
    {
        var response = await _factory.CreateClient().GetAsync("/api/bookings/my-bookings");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CrearReserva_YConsultarla_FlujoCompleto()
    {
        var userId = Guid.NewGuid();
        var deskId = await SeedDeskAsync(TenantA);
        var client = _factory.CreateClientFor(userId, TenantA);

        var create = await client.PostAsJsonAsync("/api/bookings", NewBooking(deskId));
        Assert.Equal(HttpStatusCode.OK, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<ApiResponse<BookingResponse>>();
        Assert.True(created!.Success);
        Assert.Equal(userId, created.Data!.UserId);
        Assert.Equal(BookingStatus.Confirmed, created.Data.Status);

        var get = await client.GetAsync($"/api/bookings/{created.Data.Id}");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        var fetched = await get.Content.ReadFromJsonAsync<ApiResponse<BookingResponse>>();
        Assert.Equal(deskId, fetched!.Data!.DeskId);

        var mine = await client.GetFromJsonAsync<ApiResponse<PagedResponse<BookingResponse>>>("/api/bookings/my-bookings");
        Assert.Contains(mine!.Data!.Items, b => b.Id == created.Data.Id);
    }

    [Fact]
    public async Task CrearReserva_FranjaOcupada_Devuelve400ConConflicto()
    {
        var deskId = await SeedDeskAsync(TenantA);
        var first = await _factory.CreateClientFor(Guid.NewGuid(), TenantA)
            .PostAsJsonAsync("/api/bookings", NewBooking(deskId, 9, 11));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await _factory.CreateClientFor(Guid.NewGuid(), TenantA)
            .PostAsJsonAsync("/api/bookings", NewBooking(deskId, 10, 12));

        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        var body = await second.Content.ReadFromJsonAsync<ApiResponse<BookingResponse>>();
        Assert.Equal("Resource is already booked for the selected time slot", body!.Message);
    }

    [Fact]
    public async Task ConsultarReserva_DeOtroTenant_Devuelve404()
    {
        var deskId = await SeedDeskAsync(TenantA);
        var create = await _factory.CreateClientFor(Guid.NewGuid(), TenantA)
            .PostAsJsonAsync("/api/bookings", NewBooking(deskId));
        var created = await create.Content.ReadFromJsonAsync<ApiResponse<BookingResponse>>();

        var response = await _factory.CreateClientFor(Guid.NewGuid(), TenantB)
            .GetAsync($"/api/bookings/{created!.Data!.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CancelarReserva_LiberaLaFranja()
    {
        var userId = Guid.NewGuid();
        var deskId = await SeedDeskAsync(TenantA);
        var client = _factory.CreateClientFor(userId, TenantA);
        var create = await client.PostAsJsonAsync("/api/bookings", NewBooking(deskId, 14, 16));
        var id = (await create.Content.ReadFromJsonAsync<ApiResponse<BookingResponse>>())!.Data!.Id;

        var cancel = await client.PostAsJsonAsync($"/api/bookings/{id}/cancel",
            new CancelBookingRequest { BookingId = id, Reason = "Cambio de planes" });
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);

        var again = await _factory.CreateClientFor(Guid.NewGuid(), TenantA)
            .PostAsJsonAsync("/api/bookings", NewBooking(deskId, 14, 16));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
    }
}
