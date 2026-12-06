using DriveOps.Controllers.Api;
using DriveOps.Data;
using DriveOps.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace DriveOps.Booking.Tests;

public class ApiVehiclesControllerTests
{
    [Fact]
    public async Task Create_DuplicateRegistration_ReturnsConflict()
    {
        await using var db = await TestDatabase.CreateAsync();
        await db.SeedAsync(context => context.Vehicles.Add(Vehicle(1, "EXISTING")));
        await using var context = db.Context();

        Assert.IsType<ConflictObjectResult>(await new ApiVehiclesController(context).Create(Request("EXISTING"), default));
        await using var verify = db.Context();
        Assert.Equal(1, await verify.Vehicles.CountAsync());
    }

    [Fact]
    public async Task Update_DuplicateRegistration_ReturnsConflictWithoutChangingVehicle()
    {
        await using var db = await TestDatabase.CreateAsync();
        await db.SeedAsync(context => context.Vehicles.AddRange(Vehicle(1, "FIRST"), Vehicle(2, "SECOND")));
        await using var context = db.Context();

        Assert.IsType<ConflictObjectResult>(await new ApiVehiclesController(context).Update(1, Request("SECOND"), default));
        await using var verify = db.Context();
        Assert.Equal("FIRST", (await verify.Vehicles.FindAsync(1))!.RegistrationNumber);
    }

    [Theory]
    [InlineData("booking")]
    [InlineData("fuel")]
    [InlineData("maintenance")]
    public async Task Delete_WithHistory_ReturnsConflict(string history)
    {
        await using var db = await TestDatabase.CreateAsync();
        await db.SeedAsync(context =>
        {
            context.Vehicles.Add(Vehicle(1, "FIRST"));
            switch (history)
            {
                case "booking":
                    context.VehicleBookings.Add(new VehicleBooking { VehicleID = 1, UserId = "user", Purpose = "Test", StartAt = DateTime.UtcNow, EndAt = DateTime.UtcNow.AddHours(1), Status = "Cancelled" });
                    break;
                case "fuel":
                    context.FuelLogs.Add(new FuelLog { VehicleID = 1, Litres = 1, TotalCost = 1 });
                    break;
                case "maintenance":
                    context.MaintenanceRecords.Add(new MaintenanceRecord { VehicleID = 1, Title = "Service" });
                    break;
            }
        });
        await using var context = db.Context();

        Assert.IsType<ConflictObjectResult>(await new ApiVehiclesController(context).Delete(1, default));
        await using var verify = db.Context();
        Assert.True(await verify.Vehicles.AnyAsync(v => v.VehicleID == 1));
    }

    [Fact]
    public async Task CreateUpdateDelete_PersistsChanges()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var context = db.Context();
        var controller = new ApiVehiclesController(context);

        var created = Assert.IsType<CreatedAtActionResult>(await controller.Create(Request("FIRST"), default));
        Assert.Equal(nameof(ApiVehiclesController.Details), created.ActionName);
        var dto = Assert.IsType<VehicleDto>(created.Value);
        Assert.True(dto.VehicleId > 0);
        await using (var verify = db.Context())
            Assert.Equal("FIRST", (await verify.Vehicles.FindAsync(dto.VehicleId))!.RegistrationNumber);

        var updated = Assert.IsType<OkObjectResult>(await controller.Update(dto.VehicleId, Request("UPDATED"), default));
        Assert.Equal("UPDATED", Assert.IsType<VehicleDto>(updated.Value).RegistrationNumber);
        await using (var verify = db.Context())
            Assert.Equal("UPDATED", (await verify.Vehicles.FindAsync(dto.VehicleId))!.RegistrationNumber);

        Assert.IsType<NoContentResult>(await controller.Delete(dto.VehicleId, default));
        await using (var verify = db.Context())
            Assert.Null(await verify.Vehicles.FindAsync(dto.VehicleId));
    }

    [Fact]
    public async Task MissingVehicle_ReturnsNotFound()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var context = db.Context();
        var controller = new ApiVehiclesController(context);

        Assert.IsType<NotFoundResult>(await controller.Update(99, Request("NEW"), default));
        Assert.IsType<NotFoundResult>(await controller.Delete(99, default));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UniqueRegistrationRace_ReturnsConflict(bool update)
    {
        await using var db = await TestDatabase.CreateAsync();
        if (update)
            await db.SeedAsync(context => context.Vehicles.Add(Vehicle(1, "FIRST")));
        var interceptor = new BeforeSaveInterceptor(() => db.SeedAsync(context => context.Vehicles.Add(Vehicle(2, "RACE"))));
        await using var context = db.Context(interceptor);
        var controller = new ApiVehiclesController(context);

        var result = update
            ? await controller.Update(1, Request("RACE"), default)
            : await controller.Create(Request("RACE"), default);

        Assert.True(interceptor.Invoked);
        Assert.IsType<ConflictObjectResult>(result);
        await using var verify = db.Context();
        Assert.Equal(1, await verify.Vehicles.CountAsync(v => v.RegistrationNumber == "RACE"));
        if (update)
            Assert.Equal("FIRST", (await verify.Vehicles.FindAsync(1))!.RegistrationNumber);
    }

    [Fact]
    public async Task Delete_HistoryAddedAfterPrecheck_ReturnsConflict()
    {
        await using var db = await TestDatabase.CreateAsync();
        await db.SeedAsync(context => context.Vehicles.Add(Vehicle(1, "FIRST")));
        var interceptor = new BeforeSaveInterceptor(() => db.SeedAsync(context => context.FuelLogs.Add(
            new FuelLog { VehicleID = 1, Litres = 1, TotalCost = 1 })));
        await using var context = db.Context(interceptor);

        var result = await new ApiVehiclesController(context).Delete(1, default);

        Assert.True(interceptor.Invoked);
        Assert.IsType<ConflictObjectResult>(result);
        await using var verify = db.Context();
        Assert.True(await verify.Vehicles.AnyAsync(v => v.VehicleID == 1));
        Assert.True(await verify.FuelLogs.AnyAsync(v => v.VehicleID == 1));
    }

    private static Vehicle Vehicle(int id, string registration) => new()
    {
        VehicleID = id, Make = "Make", Model = "Model", RegistrationNumber = registration, ManufactureYear = 2020
    };

    private static VehicleRequest Request(string registration) => new()
    {
        Make = "Make", Model = "Model", RegistrationNumber = registration,
        ManufactureYear = 2020, CurrentMileage = 10, Status = "Active"
    };

    private sealed class BeforeSaveInterceptor(Func<Task> action) : SaveChangesInterceptor
    {
        public bool Invoked { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Invoked = true;
            await action();
            return result;
        }
    }

    private sealed class TestDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection connection = new("Data Source=:memory:;Foreign Keys=True");

        public static async Task<TestDatabase> CreateAsync()
        {
            var db = new TestDatabase();
            await db.connection.OpenAsync();
            await using var context = db.Context();
            await context.Database.EnsureCreatedAsync();
            return db;
        }

        public ApplicationDbContext Context(SaveChangesInterceptor? interceptor = null)
        {
            var builder = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection);
            if (interceptor is not null) builder.AddInterceptors(interceptor);
            return new ApplicationDbContext(builder.Options);
        }

        public async Task SeedAsync(Action<ApplicationDbContext> seed)
        {
            await using var context = Context();
            seed(context);
            await context.SaveChangesAsync();
        }

        public ValueTask DisposeAsync() => connection.DisposeAsync();
    }
}