using System.Security.Claims;
using DriveOps.Controllers.Api;
using DriveOps.Data;
using DriveOps.Models;
using DriveOps.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DriveOps.Booking.Tests;

public class ApiBookingsControllerTests
{
    [Fact]
    public async Task Create_UsesAuthenticatedUserAndCreatesPendingBooking()
    {
        await using var db = await TestDatabase.CreateAsync();
        await db.SeedAsync(context => context.Vehicles.Add(Vehicle(1, "ACTIVE")));
        await using var context = db.Context();
        var controller = Controller(context, "user-1");
        var start = DateTime.Now.AddHours(3);

        var result = await controller.Create(Request(1, start, start.AddHours(1)), default);

        var created = Assert.IsType<CreatedAtActionResult>(result);
        var dto = Assert.IsType<BookingDto>(created.Value);
        Assert.Equal("user-1", dto.UserId);
        Assert.Equal("Pending", dto.Status);
        Assert.Equal(0, dto.StartAt.Second);
        await using var verify = db.Context();
        Assert.Equal("user-1", (await verify.VehicleBookings.SingleAsync()).UserId);
    }

    [Fact]
    public async Task Create_OverlappingBookingReturnsConflict()
    {
        await using var db = await TestDatabase.CreateAsync();
        var start = DateTime.Now.AddHours(4);
        await db.SeedAsync(context =>
        {
            context.Vehicles.Add(Vehicle(1, "ACTIVE"));
            context.VehicleBookings.Add(Booking(1, "other-user", start, start.AddHours(1), "Pending"));
        });
        await using var context = db.Context();
        var result = await Controller(context, "user-1")
            .Create(Request(1, start.AddMinutes(30), start.AddHours(2)), default);

        Assert.IsType<ConflictObjectResult>(result);
        await using var verify = db.Context();
        Assert.Equal(1, await verify.VehicleBookings.CountAsync());
    }

    [Fact]
    public async Task Details_HidesAnotherUsersBooking()
    {
        await using var db = await TestDatabase.CreateAsync();
        await db.SeedAsync(context =>
        {
            context.Vehicles.Add(Vehicle(1, "ACTIVE"));
            context.VehicleBookings.Add(Booking(1, "other-user", DateTime.Now.AddDays(1), DateTime.Now.AddDays(1).AddHours(1), "Pending"));
        });
        await using var context = db.Context();

        var result = await Controller(context, "user-1").Details(1, default);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Cancel_DoesNotAllowAnotherUserToCancelBooking()
    {
        await using var db = await TestDatabase.CreateAsync();
        await db.SeedAsync(context =>
        {
            context.Vehicles.Add(Vehicle(1, "ACTIVE"));
            context.VehicleBookings.Add(Booking(1, "other-user", DateTime.Now.AddDays(1), DateTime.Now.AddDays(1).AddHours(1), "Pending"));
        });
        await using var context = db.Context();

        var result = await Controller(context, "user-1").Cancel(1, default);

        Assert.IsType<ForbidResult>(result);
        Assert.Equal("Pending", (await context.VehicleBookings.FindAsync(1))!.Status);
    }

    [Fact]
    public async Task SetStatus_RejectsApprovalWhenAnotherBookingOverlaps()
    {
        await using var db = await TestDatabase.CreateAsync();
        var start = DateTime.Now.AddDays(1);
        await db.SeedAsync(context =>
        {
            context.Vehicles.Add(Vehicle(1, "ACTIVE"));
            context.VehicleBookings.AddRange(
                Booking(1, "first-user", start, start.AddHours(1), "Pending"),
                Booking(1, "second-user", start.AddMinutes(30), start.AddHours(2), "Pending"));
        });
        await using var context = db.Context();

        var result = await Controller(context, "admin", isAdmin: true)
            .SetStatus(1, new BookingStatusRequest { Status = "Approved" }, default);

        Assert.IsType<ConflictObjectResult>(result);
        Assert.Equal("Pending", (await context.VehicleBookings.FindAsync(1))!.Status);
    }

    private static ApiBookingsController Controller(ApplicationDbContext context, string userId, bool isAdmin = false)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId) };
        if (isAdmin) claims.Add(new Claim(ClaimTypes.Role, "Admin"));
        var controller = new ApiBookingsController(context, new BookingService(new EfBookingAvailability(context)));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"))
            }
        };
        return controller;
    }

    private static BookingRequest Request(int vehicleId, DateTime start, DateTime end) => new()
    {
        VehicleId = vehicleId, Purpose = "Test trip", StartAt = start, EndAt = end
    };

    private static Vehicle Vehicle(int id, string registration) => new()
    {
        VehicleID = id, Make = "Make", Model = "Model", RegistrationNumber = registration,
        ManufactureYear = 2020, CurrentMileage = 10, Status = "Active"
    };

    private static VehicleBooking Booking(int vehicleId, string userId, DateTime start, DateTime end, string status) => new()
    {
        VehicleID = vehicleId, UserId = userId, Purpose = "Test", StartAt = start, EndAt = end, Status = status
    };

    private sealed class TestDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection connection = new("Data Source=:memory:;Foreign Keys=True");

        public static async Task<TestDatabase> CreateAsync()
        {
            var database = new TestDatabase();
            await database.connection.OpenAsync();
            await using var context = database.Context();
            await context.Database.EnsureCreatedAsync();
            return database;
        }

        public ApplicationDbContext Context() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection).Options);

        public async Task SeedAsync(Action<ApplicationDbContext> seed)
        {
            await using var context = Context();
            seed(context);
            await context.SaveChangesAsync();
        }

        public ValueTask DisposeAsync() => connection.DisposeAsync();
    }
}