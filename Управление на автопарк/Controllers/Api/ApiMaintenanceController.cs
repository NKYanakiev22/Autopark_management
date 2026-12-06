using System.ComponentModel.DataAnnotations;
using DriveOps.Data;
using DriveOps.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveOps.Controllers.Api;

[ApiController]
[Route("api/maintenance")]
[Authorize(Roles = "Admin")]
public sealed class ApiMaintenanceController(ApplicationDbContext context) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var records = await context.MaintenanceRecords.AsNoTracking().Include(record => record.Vehicle)
            .OrderByDescending(record => record.ServiceDate).ToListAsync(cancellationToken);
        return Ok(records.Select(ToDto));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var record = await context.MaintenanceRecords.AsNoTracking().Include(item => item.Vehicle)
            .FirstOrDefaultAsync(item => item.MaintenanceRecordID == id, cancellationToken);
        return record is null ? NotFound() : Ok(ToDto(record));
    }

    [HttpPost]
    [Consumes("application/json")]
    public async Task<IActionResult> Create(MaintenanceRequest request, CancellationToken cancellationToken)
    {
        if (request.ServiceDate is null || request.ServiceDate == DateTime.MinValue)
            return BadRequest(new { error = "Provide a valid service date." });
        if (!await context.Vehicles.AnyAsync(vehicle => vehicle.VehicleID == request.VehicleId, cancellationToken))
            return BadRequest(new { error = "Select a valid vehicle." });
        var record = new MaintenanceRecord();
        Apply(request, record);
        context.MaintenanceRecords.Add(record);
        await context.SaveChangesAsync(cancellationToken);
        await context.Entry(record).Reference(item => item.Vehicle).LoadAsync(cancellationToken);
        return CreatedAtAction(nameof(Details), new { id = record.MaintenanceRecordID }, ToDto(record));
    }

    [HttpPut("{id:int}")]
    [Consumes("application/json")]
    public async Task<IActionResult> Update(int id, MaintenanceRequest request, CancellationToken cancellationToken)
    {
        var record = await context.MaintenanceRecords.FindAsync([id], cancellationToken);
        if (record is null) return NotFound();
        if (request.ServiceDate is null || request.ServiceDate == DateTime.MinValue)
            return BadRequest(new { error = "Provide a valid service date." });
        if (!await context.Vehicles.AnyAsync(vehicle => vehicle.VehicleID == request.VehicleId, cancellationToken))
            return BadRequest(new { error = "Select a valid vehicle." });
        Apply(request, record);
        await context.SaveChangesAsync(cancellationToken);
        await context.Entry(record).Reference(item => item.Vehicle).LoadAsync(cancellationToken);
        return Ok(ToDto(record));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var record = await context.MaintenanceRecords.FindAsync([id], cancellationToken);
        if (record is null) return NotFound();
        context.MaintenanceRecords.Remove(record);
        await context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private static void Apply(MaintenanceRequest request, MaintenanceRecord record)
    {
        record.VehicleID = request.VehicleId;
        record.Title = request.Title;
        record.Notes = request.Notes;
        record.ServiceDate = request.ServiceDate!.Value;
        record.Cost = request.Cost;
        record.Status = request.Status;
    }
    private static MaintenanceDto ToDto(MaintenanceRecord record) => new(record.MaintenanceRecordID,
        record.VehicleID, record.Vehicle?.RegistrationNumber ?? string.Empty, record.Title, record.Notes,
        record.ServiceDate, record.Cost, record.Status);
}

public sealed class MaintenanceRequest
{
    [Range(1, int.MaxValue)] public int VehicleId { get; set; }
    [Required, StringLength(120)] public string Title { get; set; } = string.Empty;
    [StringLength(1000)] public string? Notes { get; set; }
    [Required] public DateTime? ServiceDate { get; set; }
    [Range(typeof(decimal), "0", "999999.99")] public decimal Cost { get; set; }
    [Required, StringLength(30)] public string Status { get; set; } = "Scheduled";
}

public sealed record MaintenanceDto(int MaintenanceRecordId, int VehicleId, string RegistrationNumber,
    string Title, string? Notes, DateTime ServiceDate, decimal Cost, string Status);