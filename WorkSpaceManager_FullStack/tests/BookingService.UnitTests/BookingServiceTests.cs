using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WorkSpaceManager.BookingService.Data;
using WorkSpaceManager.Shared.DTOs;
using WorkSpaceManager.Shared.Models;
using Xunit;
using BookingSvc = WorkSpaceManager.BookingService.Services.BookingService;

namespace WorkSpaceManager.BookingService.UnitTests;

/// <summary>
/// Pruebas unitarias de las reglas de negocio de BookingService.
/// Usan EF Core InMemory: no necesitan SQL Server y se ejecutan en el runner de CI.
/// </summary>
public class BookingServiceTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    private static BookingDbContext NewContext()
    {
        var options = new DbContextOptionsBuilder<BookingDbContext>()
            .UseInMemoryDatabase($"booking-tests-{Guid.NewGuid()}")
            .Options;
        return new BookingDbContext(options);
    }

    private static BookingSvc NewService(BookingDbContext ctx) =>
        new(ctx, NullLogger<BookingSvc>.Instance);

    private static Desk SeedDesk(BookingDbContext ctx, bool available = true)
    {
        var building = new Building { TenantId = TenantId, Name = "Sede central" };
        var floor = new Floor { TenantId = TenantId, BuildingId = building.Id, Building = building, Name = "Planta 1", FloorNumber = 1 };
        var desk = new Desk
        {
            TenantId = TenantId,
            FloorId = floor.Id,
            Floor = floor,
            DeskNumber = "D-101",
            IsAvailable = available
        };
        ctx.Buildings.Add(building);
        ctx.Floors.Add(floor);
        ctx.Desks.Add(desk);
        ctx.SaveChanges();
        return desk;
    }

    private static CreateBookingRequest Request(Guid? deskId, int startHour = 9, int endHour = 11) => new()
    {
        DeskId = deskId,
        BookingDate = DateTime.UtcNow.Date.AddDays(1),
        StartTime = TimeSpan.FromHours(startHour),
        EndTime = TimeSpan.FromHours(endHour),
        Purpose = "Trabajo presencial"
    };

    [Fact]
    public async Task CreateBooking_SinPuestoNiSala_DevuelveError()
    {
        using var ctx = NewContext();
        var result = await NewService(ctx).CreateBookingAsync(UserId, TenantId, Request(null));

        Assert.False(result.Success);
        Assert.Equal("Either DeskId or MeetingRoomId must be provided", result.Message);
    }

    [Fact]
    public async Task CreateBooking_PuestoYSalaALaVez_DevuelveError()
    {
        using var ctx = NewContext();
        var request = Request(Guid.NewGuid());
        request.MeetingRoomId = Guid.NewGuid();

        var result = await NewService(ctx).CreateBookingAsync(UserId, TenantId, request);

        Assert.False(result.Success);
        Assert.Equal("Cannot book both desk and meeting room", result.Message);
    }

    [Theory]
    [InlineData(11, 9)]
    [InlineData(10, 10)]
    public async Task CreateBooking_FinNoPosteriorAlInicio_DevuelveError(int start, int end)
    {
        using var ctx = NewContext();
        var result = await NewService(ctx).CreateBookingAsync(UserId, TenantId, Request(Guid.NewGuid(), start, end));

        Assert.False(result.Success);
        Assert.Equal("End time must be after start time", result.Message);
    }

    [Fact]
    public async Task CreateBooking_PuestoInexistente_DevuelveError()
    {
        using var ctx = NewContext();
        var result = await NewService(ctx).CreateBookingAsync(UserId, TenantId, Request(Guid.NewGuid()));

        Assert.False(result.Success);
        Assert.Equal("Desk not found", result.Message);
    }

    [Fact]
    public async Task CreateBooking_PuestoNoDisponible_DevuelveError()
    {
        using var ctx = NewContext();
        var desk = SeedDesk(ctx, available: false);

        var result = await NewService(ctx).CreateBookingAsync(UserId, TenantId, Request(desk.Id));

        Assert.False(result.Success);
        Assert.Equal("Desk is not available", result.Message);
    }

    [Fact]
    public async Task CreateBooking_PuestoLibre_CreaReservaConfirmada()
    {
        using var ctx = NewContext();
        var desk = SeedDesk(ctx);

        var result = await NewService(ctx).CreateBookingAsync(UserId, TenantId, Request(desk.Id));

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Equal(BookingStatus.Confirmed, result.Data!.Status);
        Assert.Equal(1, await ctx.Bookings.CountAsync());
    }

    [Fact]
    public async Task CreateBooking_FranjaSolapada_DevuelveConflicto()
    {
        using var ctx = NewContext();
        var desk = SeedDesk(ctx);
        var service = NewService(ctx);
        await service.CreateBookingAsync(UserId, TenantId, Request(desk.Id, 9, 11));

        var result = await service.CreateBookingAsync(Guid.NewGuid(), TenantId, Request(desk.Id, 10, 12));

        Assert.False(result.Success);
        Assert.Equal("Resource is already booked for the selected time slot", result.Message);
    }

    [Fact]
    public async Task CreateBooking_FranjaContigua_NoHayConflicto()
    {
        using var ctx = NewContext();
        var desk = SeedDesk(ctx);
        var service = NewService(ctx);
        await service.CreateBookingAsync(UserId, TenantId, Request(desk.Id, 9, 11));

        var result = await service.CreateBookingAsync(Guid.NewGuid(), TenantId, Request(desk.Id, 11, 13));

        Assert.True(result.Success, result.Message);
    }

    [Fact]
    public async Task CancelBooking_DosVeces_LaSegundaFalla()
    {
        using var ctx = NewContext();
        var desk = SeedDesk(ctx);
        var service = NewService(ctx);
        var created = await service.CreateBookingAsync(UserId, TenantId, Request(desk.Id));
        var id = created.Data!.Id;

        var first = await service.CancelBookingAsync(id, UserId, TenantId, new CancelBookingRequest { BookingId = id, Reason = "Viaje" });
        var second = await service.CancelBookingAsync(id, UserId, TenantId, new CancelBookingRequest { BookingId = id, Reason = "Viaje" });

        Assert.True(first.Success, first.Message);
        Assert.False(second.Success);
        Assert.Equal("Booking is already cancelled", second.Message);
    }
}
