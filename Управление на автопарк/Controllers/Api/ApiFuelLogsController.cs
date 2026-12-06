using System.ComponentModel.DataAnnotations;
using DriveOps.Data;
using DriveOps.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveOps.Controllers.Api;

[ApiController]
[Route("api/fuel-logs")]
[Authorize(Roles = "Admin")]
public sealed class ApiFuelLogsController(ApplicationDbContext context) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var logs = await context.FuelLogs.AsNoTracking().Include(log => log.Vehicle)
            .OrderByDescending(log => log.FuelDate).ToListAsync(cancellationToken);
        return Ok(logs.Select(ToDto));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var log = await context.FuelLogs.AsNoTracking().Include(item => item.Vehicle)
            .FirstOrDefaultAsync(item => item.FuelLogID == id, cancellationToken);
        return log is null ? NotFound() : Ok(ToDto(log));
    }

    [HttpPost]
    [Consumes("application/json")]
    public async Task<IActionResult> Create(FuelLogRequest request, CancellationToken cancellationToken)
    {
        if (request.FuelDate is null || request.FuelDate == DateTime.MinValue)
            return BadRequest(new { error = "Provide a valid fuel date." });
        if (!await context.Vehicles.AnyAsync(vehicle => vehicle.VehicleID == request.VehicleId, cancellationToken))
            return BadRequest(new { error = "Select a valid vehicle." });
        var log = new FuelLog();
        Apply(request, log);
        context.FuelLogs.Add(log);
        await context.SaveChangesAsync(cancellationToken);
        await context.Entry(log).Reference(item => item.Vehicle).LoadAsync(cancellationToken);
        return CreatedAtAction(nameof(Details), new { id = log.FuelLogID }, ToDto(log));
    }

    [HttpPut("{id:int}")]
    [Consumes("application/json")]
    public async Task<IActionResult> Update(int id, FuelLogRequest request, CancellationToken cancellationToken)
    {
        var log = await context.FuelLogs.FindAsync([id], cancellationToken);
        if (log is null) return NotFound();
        if (request.FuelDate is null || request.FuelDate == DateTime.MinValue)
            return BadRequest(new { error = "Provide a valid fuel date." });
        if (!await context.Vehicles.AnyAsync(vehicle => vehicle.VehicleID == request.VehicleId, cancellationToken))
            return BadRequest(new { error = "Select a valid vehicle." });
        Apply(request, log);
        await context.SaveChangesAsync(cancellationToken);
        await context.Entry(log).Reference(item => item.Vehicle).LoadAsync(cancellationToken);
        return Ok(ToDto(log));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var log = await context.FuelLogs.FindAsync([id], cancellationToken);
        if (log is null) return NotFound();
        context.FuelLogs.Remove(log);
        await context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private static void Apply(FuelLogRequest request, FuelLog log)
    {
        log.VehicleID = request.VehicleId;
        log.FuelDate = request.FuelDate!.Value;
        log.Litres = request.Litres;
        log.TotalCost = request.TotalCost;
    }
    private static FuelLogDto ToDto(FuelLog log) => new(log.FuelLogID, log.VehicleID,
        log.Vehicle?.RegistrationNumber ?? string.Empty, log.FuelDate, log.Litres, log.TotalCost);
}

public sealed class FuelLogRequest
{
    [Range(1, int.MaxValue)] public int VehicleId { get; set; }
    [Required] public DateTime? FuelDate { get; set; }
    [Range(typeof(decimal), "0.01", "9999.99")] public decimal Litres { get; set; }
    [Range(typeof(decimal), "0.01", "999999.99")] public decimal TotalCost { get; set; }
}

public sealed record FuelLogDto(int FuelLogId, int VehicleId, string RegistrationNumber,
    DateTime FuelDate, decimal Litres, decimal TotalCost);