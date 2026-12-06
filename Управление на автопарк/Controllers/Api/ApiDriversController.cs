using System.ComponentModel.DataAnnotations;
using DriveOps.Data;
using DriveOps.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DriveOps.Controllers.Api;

[ApiController]
[Route("api/drivers")]
[Authorize(Roles = "Admin")]
public sealed class ApiDriversController(ApplicationDbContext context) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(string? search, CancellationToken cancellationToken)
    {
        var query = context.Drivers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(driver => driver.FullName.Contains(search) || driver.Email.Contains(search) || driver.LicenseNumber.Contains(search));
        var drivers = await query.OrderBy(driver => driver.FullName).ToListAsync(cancellationToken);
        return Ok(drivers.Select(ToDto));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var driver = await context.Drivers.AsNoTracking().FirstOrDefaultAsync(item => item.DriverID == id, cancellationToken);
        return driver is null ? NotFound() : Ok(ToDto(driver));
    }

    [HttpPost]
    [Consumes("application/json")]
    public async Task<IActionResult> Create(DriverRequest request, CancellationToken cancellationToken)
    {
        if (request.LicenseExpiry is null || request.LicenseExpiry == DateTime.MinValue)
            return BadRequest(new { error = "Provide a valid license expiry date." });
        if (await context.Drivers.AnyAsync(driver => driver.Email == request.Email, cancellationToken))
            return Conflict(new { error = "A driver with this email already exists." });
        var driver = new Driver();
        Apply(request, driver);
        context.Drivers.Add(driver);
        try { await context.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException exception) when (IsUniqueConstraint(exception))
        { return Conflict(new { error = "A driver with this email already exists." }); }
        return CreatedAtAction(nameof(Details), new { id = driver.DriverID }, ToDto(driver));
    }

    [HttpPut("{id:int}")]
    [Consumes("application/json")]
    public async Task<IActionResult> Update(int id, DriverRequest request, CancellationToken cancellationToken)
    {
        var driver = await context.Drivers.FindAsync([id], cancellationToken);
        if (driver is null) return NotFound();
        if (request.LicenseExpiry is null || request.LicenseExpiry == DateTime.MinValue)
            return BadRequest(new { error = "Provide a valid license expiry date." });
        if (await context.Drivers.AnyAsync(item => item.DriverID != id && item.Email == request.Email, cancellationToken))
            return Conflict(new { error = "A driver with this email already exists." });
        Apply(request, driver);
        try { await context.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException exception) when (IsUniqueConstraint(exception))
        { return Conflict(new { error = "A driver with this email already exists." }); }
        return Ok(ToDto(driver));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var driver = await context.Drivers.FindAsync([id], cancellationToken);
        if (driver is null) return NotFound();
        context.Drivers.Remove(driver);
        await context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private static bool IsUniqueConstraint(DbUpdateException exception) =>
        exception.InnerException is SqliteException { SqliteErrorCode: 19, SqliteExtendedErrorCode: 2067 };
    private static void Apply(DriverRequest request, Driver driver)
    {
        driver.FullName = request.FullName;
        driver.Email = request.Email;
        driver.Phone = request.Phone;
        driver.LicenseNumber = request.LicenseNumber;
        driver.LicenseExpiry = request.LicenseExpiry!.Value;
        driver.Status = request.Status;
    }
    private static DriverDto ToDto(Driver driver) => new(driver.DriverID, driver.FullName, driver.Email,
        driver.Phone, driver.LicenseNumber, driver.LicenseExpiry, driver.Status);
}

public sealed class DriverRequest
{
    [Required, StringLength(100)] public string FullName { get; set; } = string.Empty;
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = string.Empty;
    [StringLength(30)] public string? Phone { get; set; }
    [Required, StringLength(50)] public string LicenseNumber { get; set; } = string.Empty;
    [Required] public DateTime? LicenseExpiry { get; set; }
    [Required, StringLength(30)] public string Status { get; set; } = "Available";
}

public sealed record DriverDto(int DriverId, string FullName, string Email, string? Phone,
    string LicenseNumber, DateTime LicenseExpiry, string Status);