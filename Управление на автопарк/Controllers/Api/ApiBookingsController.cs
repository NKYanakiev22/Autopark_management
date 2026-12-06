using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using DriveOps.Data;
using DriveOps.Models;
using DriveOps.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveOps.Controllers.Api;

[ApiController]
[Route("api/bookings")]
[Authorize]
public sealed class ApiBookingsController(ApplicationDbContext context, BookingService bookingService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        IQueryable<VehicleBooking> query = context.VehicleBookings.AsNoTracking().Include(booking => booking.Vehicle);
        if (!User.IsInRole("Admin"))
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            query = query.Where(booking => booking.UserId == userId);
        }

        var bookings = await query.OrderByDescending(booking => booking.StartAt).ToListAsync(cancellationToken);
        return Ok(bookings.Select(ToDto));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var query = context.VehicleBookings.AsNoTracking().Include(booking => booking.Vehicle)
            .Where(booking => booking.VehicleBookingID == id);
        if (!User.IsInRole("Admin"))
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            query = query.Where(booking => booking.UserId == userId);
        }

        var booking = await query.FirstOrDefaultAsync(cancellationToken);
        return booking is null ? NotFound() : Ok(ToDto(booking));
    }

    [HttpPost]
    [Consumes("application/json")]
    public async Task<IActionResult> Create(BookingRequest request, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Unauthorized();

        var startAt = TruncateToMinute(ToLocal(request.StartAt!.Value));
        var endAt = TruncateToMinute(ToLocal(request.EndAt!.Value));
        var now = DateTime.Now;
        if (!await context.Vehicles.AnyAsync(vehicle => vehicle.VehicleID == request.VehicleId && vehicle.Status == "Active", cancellationToken))
            return BadRequest(new { error = "Choose an active vehicle." });
        if (!bookingService.IsPeriodValid(startAt, endAt, now))
            return BadRequest(new { error = "Choose a future start time and an end time after the start." });

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await bookingService.HasConflictAsync(request.VehicleId, startAt, endAt))
            return Conflict(new { error = "This vehicle already has a booking during that time." });

        var booking = new VehicleBooking
        {
            VehicleID = request.VehicleId,
            UserId = userId,
            Purpose = request.Purpose,
            StartAt = startAt,
            EndAt = endAt,
            Status = "Pending",
            CreatedAt = DateTime.UtcNow
        };
        context.VehicleBookings.Add(booking);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await context.Entry(booking).Reference(item => item.Vehicle).LoadAsync(cancellationToken);
        return CreatedAtAction(nameof(Details), new { id = booking.VehicleBookingID }, ToDto(booking));
    }

    [HttpPost("{id:int}/cancel")]
    [Consumes("application/json")]
    public async Task<IActionResult> Cancel(int id, CancellationToken cancellationToken)
    {
        var booking = await context.VehicleBookings.FindAsync([id], cancellationToken);
        if (booking is null) return NotFound();
        if (!User.IsInRole("Admin") &&
            (booking.UserId != User.FindFirstValue(ClaimTypes.NameIdentifier) || booking.Status == "Cancelled"))
            return Forbid();

        booking.Status = "Cancelled";
        await context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPut("{id:int}/status")]
    [Authorize(Roles = "Admin")]
    [Consumes("application/json")]
    public async Task<IActionResult> SetStatus(int id, BookingStatusRequest request, CancellationToken cancellationToken)
    {
        if (request.Status is not ("Approved" or "Cancelled"))
            return BadRequest(new { error = "Status must be Approved or Cancelled." });

        var booking = await context.VehicleBookings.FindAsync([id], cancellationToken);
        if (booking is null) return NotFound();
        if (request.Status == "Approved")
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            if (await context.VehicleBookings.AnyAsync(other =>
                    other.VehicleID == booking.VehicleID && other.VehicleBookingID != booking.VehicleBookingID &&
                    other.Status != "Cancelled" && other.StartAt < booking.EndAt && booking.StartAt < other.EndAt,
                    cancellationToken))
                return Conflict(new { error = "This vehicle already has a booking during that time." });
            booking.Status = request.Status;
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        else
        {
            booking.Status = request.Status;
            await context.SaveChangesAsync(cancellationToken);
        }

        return Ok(new BookingStatusDto(booking.VehicleBookingID, booking.Status));
    }

    private static DateTime TruncateToMinute(DateTime value) =>
        new(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0, value.Kind);

    private static DateTime ToLocal(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value.ToLocalTime(),
        DateTimeKind.Unspecified => DateTime.SpecifyKind(value, DateTimeKind.Local),
        _ => value
    };

    private static BookingDto ToDto(VehicleBooking booking) => new(
        booking.VehicleBookingID, booking.VehicleID, booking.Vehicle?.RegistrationNumber ?? string.Empty,
        booking.UserId, booking.Purpose, booking.StartAt, booking.EndAt, booking.Status, booking.CreatedAt);
}

public sealed class BookingRequest
{
    [Range(1, int.MaxValue)]
    public int VehicleId { get; set; }
    [Required, StringLength(100)]
    public string Purpose { get; set; } = string.Empty;
    [Required]
    public DateTime? StartAt { get; set; }
    [Required]
    public DateTime? EndAt { get; set; }
}

public sealed class BookingStatusRequest
{
    [Required]
    public string Status { get; set; } = string.Empty;
}

public sealed record BookingDto(int BookingId, int VehicleId, string RegistrationNumber, string UserId,
    string Purpose, DateTime StartAt, DateTime EndAt, string Status, DateTime CreatedAt);
public sealed record BookingStatusDto(int BookingId, string Status);