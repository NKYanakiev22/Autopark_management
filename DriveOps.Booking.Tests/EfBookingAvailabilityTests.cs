using DriveOps.Data;
using DriveOps.Models;
using DriveOps.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DriveOps.Booking.Tests;

public class EfBookingAvailabilityTests
{
    private static readonly DateTime Start = new(2030, 1, 15, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(-30, 30, true)]
    [InlineData(30, 90, true)]
    [InlineData(15, 45, true)]
    [InlineData(-30, 90, true)]
    [InlineData(0, 60, true)]
    [InlineData(-30, 0, false)]
    [InlineData(60, 90, false)]
    [InlineData(-60, -30, false)]
    [InlineData(90, 120, false)]
    public async Task HasConflictAsync_IntervalBoundaries(int startMinutes, int endMinutes, bool expected)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using (var seed = new ApplicationDbContext(options))
        {
            await seed.Database.EnsureCreatedAsync();
            seed.Vehicles.Add(Vehicle(1));
            seed.VehicleBookings.Add(Booking(1, "Pending"));
            await seed.SaveChangesAsync();
        }

        await using var context = new ApplicationDbContext(options);
        var repository = new EfBookingAvailability(context);
        Assert.Equal(expected, await repository.HasConflictAsync(1, Start.AddMinutes(startMinutes), Start.AddMinutes(endMinutes)));
    }

    [Theory]
    [InlineData("Pending", true)]
    [InlineData("Approved", true)]
    [InlineData("Cancelled", false)]
    public async Task HasConflictAsync_FiltersBookingStatus(string status, bool expected)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using (var seed = new ApplicationDbContext(options))
        {
            await seed.Database.EnsureCreatedAsync();
            seed.Vehicles.Add(Vehicle(1));
            seed.VehicleBookings.Add(Booking(1, status));
            await seed.SaveChangesAsync();
        }

        await using var context = new ApplicationDbContext(options);
        Assert.Equal(expected, await new EfBookingAvailability(context).HasConflictAsync(1, Start, Start.AddHours(1)));
    }

    [Fact]
    public async Task HasConflictAsync_OtherVehicleAndCancelledBooking_DoNotConflict()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using (var seed = new ApplicationDbContext(options))
        {
            await seed.Database.EnsureCreatedAsync();
            seed.Vehicles.AddRange(Vehicle(1), Vehicle(2));
            seed.VehicleBookings.AddRange(Booking(1, "Cancelled"), Booking(2, "Approved"));
            await seed.SaveChangesAsync();
        }

        await using var context = new ApplicationDbContext(options);
        var repository = new EfBookingAvailability(context);
        Assert.False(await repository.HasConflictAsync(1, Start, Start.AddHours(1)));
        Assert.True(await repository.HasConflictAsync(2, Start, Start.AddHours(1)));
    }

    [Fact]
    public async Task HasConflictAsync_NoBookings_ReturnsFalse()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using (var seed = new ApplicationDbContext(options))
            await seed.Database.EnsureCreatedAsync();

        await using var context = new ApplicationDbContext(options);
        Assert.False(await new EfBookingAvailability(context).HasConflictAsync(1, Start, Start.AddHours(1)));
    }

    private static Vehicle Vehicle(int id) => new()
    {
        VehicleID = id,
        Make = "Make",
        Model = "Model",
        RegistrationNumber = $"TEST-{id}",
        ManufactureYear = 2020
    };

    private static VehicleBooking Booking(int vehicleId, string status) => new()
    {
        VehicleID = vehicleId,
        UserId = "test-user",
        Purpose = "Test",
        StartAt = Start,
        EndAt = Start.AddHours(1),
        Status = status
    };
}