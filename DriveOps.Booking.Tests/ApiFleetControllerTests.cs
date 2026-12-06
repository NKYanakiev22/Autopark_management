using System.Reflection;
using DriveOps.Controllers.Api;
using DriveOps.Data;
using DriveOps.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DriveOps.Booking.Tests;

public class ApiFleetControllerTests
{
    [Fact]
    public async Task CreateDriver_DuplicateEmailReturnsConflict()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.SeedAsync(context => context.Drivers.Add(Driver("person@example.test")));
        await using var context = database.Context();
        var result = await new ApiDriversController(context).Create(DriverRequest("person@example.test"), default);
        Assert.IsType<ConflictObjectResult>(result);
    }

    [Fact]
    public async Task CreateFuelLog_MissingVehicleReturnsBadRequest()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var context = database.Context();
        var result = await new ApiFuelLogsController(context).Create(
            new FuelLogRequest { VehicleId = 99, Litres = 10, TotalCost = 25 }, default);
        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task CreateFuelLog_MissingDateReturnsBadRequest()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.SeedAsync(context => context.Vehicles.Add(new Vehicle
        {
            Make = "Make", Model = "Model", RegistrationNumber = "DATE-1", ManufactureYear = 2020
        }));
        await using var context = database.Context();
        var result = await new ApiFuelLogsController(context).Create(
            new FuelLogRequest { VehicleId = 1, Litres = 10, TotalCost = 25 }, default);
        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task CreateMaintenance_MissingVehicleReturnsBadRequest()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var context = database.Context();
        var result = await new ApiMaintenanceController(context).Create(
            new MaintenanceRequest { VehicleId = 99, Title = "Service", Status = "Scheduled" }, default);
        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task CreateMaintenance_MissingDateReturnsBadRequest()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.SeedAsync(context => context.Vehicles.Add(new Vehicle
        {
            Make = "Make", Model = "Model", RegistrationNumber = "DATE-2", ManufactureYear = 2020
        }));
        await using var context = database.Context();
        var result = await new ApiMaintenanceController(context).Create(
            new MaintenanceRequest { VehicleId = 1, Title = "Service", Status = "Scheduled" }, default);
        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Reports_CombinesFleetAndFuelAggregates()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.SeedAsync(context =>
        {
            var vehicle = new Vehicle { Make = "Make", Model = "Model", RegistrationNumber = "REP-1", ManufactureYear = 2020, Status = "Active" };
            context.Vehicles.Add(vehicle);
            context.FuelLogs.Add(new FuelLog { Vehicle = vehicle, Litres = 10, TotalCost = 50 });
            context.MaintenanceRecords.Add(new MaintenanceRecord { Vehicle = vehicle, Title = "Oil", Cost = 25 });
        });
        await using var context = database.Context();

        var result = Assert.IsType<OkObjectResult>(await new ApiHomeController(context).Reports(default));
        var report = Assert.IsType<ReportsViewModel>(result.Value);
        Assert.Equal(1, report.TotalVehicles);
        Assert.Equal(1, report.ActiveVehicles);
        Assert.Equal(1, report.MaintenanceCount);
        Assert.Equal(50m, report.FuelSpend);
        Assert.Contains(report.PopularServices, service => service.Service == "Oil" && service.Count == 1);
    }

    [Fact]
    public void FleetAndReportsEndpointsRequireAdministratorRole()
    {
        Assert.Equal("Admin", typeof(ApiDriversController).GetCustomAttribute<AuthorizeAttribute>()!.Roles);
        Assert.Equal("Admin", typeof(ApiFuelLogsController).GetCustomAttribute<AuthorizeAttribute>()!.Roles);
        Assert.Equal("Admin", typeof(ApiMaintenanceController).GetCustomAttribute<AuthorizeAttribute>()!.Roles);
        var reports = typeof(ApiHomeController).GetMethod(nameof(ApiHomeController.Reports))!;
        Assert.Equal("Admin", reports.GetCustomAttribute<AuthorizeAttribute>()!.Roles);
    }

    private static Driver Driver(string email) => new()
    {
        FullName = "Example Person", Email = email, LicenseNumber = "LIC-1", Status = "Available"
    };

    private static DriverRequest DriverRequest(string email) => new()
    {
        FullName = "Example Person", Email = email, LicenseNumber = "LIC-2", LicenseExpiry = DateTime.Today.AddYears(1)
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