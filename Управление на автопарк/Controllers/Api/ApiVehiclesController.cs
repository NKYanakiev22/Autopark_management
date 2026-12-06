using System.ComponentModel.DataAnnotations;
using DriveOps.Data;
using DriveOps.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DriveOps.Controllers.Api;

[ApiController]
[Route("api/vehicles")]
[Authorize]
public sealed class ApiVehiclesController(ApplicationDbContext context) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(string? search, CancellationToken cancellationToken)
    {
        var query = VisibleVehicles();
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(v => v.Make.Contains(search) || v.Model.Contains(search) || v.RegistrationNumber.Contains(search));

        var vehicles = await query.OrderBy(v => v.RegistrationNumber)
            .Select(v => new VehicleDto(v.VehicleID, v.Make, v.Model, v.RegistrationNumber,
                v.ManufactureYear, v.CurrentMileage, v.Status))
            .ToListAsync(cancellationToken);
        return Ok(vehicles);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var vehicle = await VisibleVehicles().Where(v => v.VehicleID == id)
            .Select(v => new VehicleDto(v.VehicleID, v.Make, v.Model, v.RegistrationNumber,
                v.ManufactureYear, v.CurrentMileage, v.Status))
            .FirstOrDefaultAsync(cancellationToken);
        return vehicle is null ? NotFound() : Ok(vehicle);
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    [Consumes("application/json")]
    public async Task<IActionResult> Create(VehicleRequest request, CancellationToken cancellationToken)
    {
        if (await context.Vehicles.AnyAsync(v => v.RegistrationNumber == request.RegistrationNumber, cancellationToken))
            return Conflict(new { error = "This registration number is already in use." });

        var vehicle = new Vehicle();
        Apply(request, vehicle);
        context.Vehicles.Add(vehicle);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsSqliteConstraint(exception, 2067))
        {
            return Conflict(new { error = "This registration number is already in use." });
        }
        return CreatedAtAction(nameof(Details), new { id = vehicle.VehicleID }, ToDto(vehicle));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin")]
    [Consumes("application/json")]
    public async Task<IActionResult> Update(int id, VehicleRequest request, CancellationToken cancellationToken)
    {
        var vehicle = await context.Vehicles.FindAsync([id], cancellationToken);
        if (vehicle is null) return NotFound();
        if (await context.Vehicles.AnyAsync(v => v.VehicleID != id && v.RegistrationNumber == request.RegistrationNumber, cancellationToken))
            return Conflict(new { error = "This registration number is already in use." });

        Apply(request, vehicle);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsSqliteConstraint(exception, 2067))
        {
            return Conflict(new { error = "This registration number is already in use." });
        }
        return Ok(ToDto(vehicle));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var vehicle = await context.Vehicles.FindAsync([id], cancellationToken);
        if (vehicle is null) return NotFound();
        if (await context.FuelLogs.AnyAsync(log => log.VehicleID == id, cancellationToken) ||
            await context.MaintenanceRecords.AnyAsync(record => record.VehicleID == id, cancellationToken) ||
            await context.VehicleBookings.AnyAsync(booking => booking.VehicleID == id, cancellationToken))
            return Conflict(new { error = "This vehicle has fuel, maintenance, or booking history and cannot be deleted." });

        context.Vehicles.Remove(vehicle);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsForeignKeyConstraint(exception))
        {
            return Conflict(new { error = "This vehicle has fuel, maintenance, or booking history and cannot be deleted." });
        }
        return NoContent();
    }

    private static bool IsSqliteConstraint(DbUpdateException exception, int extendedCode) =>
        exception.InnerException is SqliteException { SqliteErrorCode: 19 } sqlite &&
        sqlite.SqliteExtendedErrorCode == extendedCode;

    private static bool IsForeignKeyConstraint(DbUpdateException exception) =>
        IsSqliteConstraint(exception, 787) ||
        (IsSqliteConstraint(exception, 1811) &&
         exception.InnerException!.Message.Contains("FOREIGN KEY constraint failed", StringComparison.Ordinal));

    private static void Apply(VehicleRequest request, Vehicle vehicle)
    {
        vehicle.Make = request.Make;
        vehicle.Model = request.Model;
        vehicle.RegistrationNumber = request.RegistrationNumber;
        vehicle.ManufactureYear = request.ManufactureYear!.Value;
        vehicle.CurrentMileage = request.CurrentMileage!.Value;
        vehicle.Status = request.Status;
    }

    private static VehicleDto ToDto(Vehicle v) => new(v.VehicleID, v.Make, v.Model, v.RegistrationNumber,
        v.ManufactureYear, v.CurrentMileage, v.Status);

    private IQueryable<Vehicle> VisibleVehicles()
    {
        var query = context.Vehicles.AsNoTracking();
        return User.IsInRole("Admin") ? query : query.Where(vehicle => vehicle.Status == "Active");
    }
}

public sealed record VehicleDto(int VehicleId, string Make, string Model, string RegistrationNumber,
    int ManufactureYear, int CurrentMileage, string Status);

public sealed class VehicleRequest
{
    [Required, StringLength(50)]
    public string Make { get; set; } = string.Empty;
    [Required, StringLength(50)]
    public string Model { get; set; } = string.Empty;
    [Required, StringLength(15)]
    public string RegistrationNumber { get; set; } = string.Empty;
    [Required, Range(1950, 2100)]
    public int? ManufactureYear { get; set; }
    [Required, Range(0, int.MaxValue)]
    public int? CurrentMileage { get; set; }
    [Required, StringLength(30)]
    public string Status { get; set; } = string.Empty;
}