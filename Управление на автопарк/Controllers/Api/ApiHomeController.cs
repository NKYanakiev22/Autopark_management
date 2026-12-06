using System.Security.Claims;
using DriveOps.Data;
using DriveOps.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveOps.Controllers.Api;

[ApiController]
[Route("api")]
[Authorize]
public sealed class ApiHomeController(ApplicationDbContext context) : ControllerBase
{
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard(CancellationToken cancellationToken)
    {
        var isAdmin = User.IsInRole("Admin");
        var bookings = context.VehicleBookings.AsNoTracking();
        if (!isAdmin)
            bookings = bookings.Where(booking => booking.UserId == User.FindFirstValue(ClaimTypes.NameIdentifier));
        var recentBookings = await bookings.Include(booking => booking.Vehicle)
            .OrderByDescending(booking => booking.StartAt).Take(5).ToListAsync(cancellationToken);
        return Ok(new DashboardDto(
            await context.Vehicles.CountAsync(cancellationToken),
            await context.Vehicles.CountAsync(vehicle => vehicle.Status == "Active", cancellationToken),
            await context.MaintenanceRecords.CountAsync(record => record.Status != "Completed", cancellationToken),
            await bookings.CountAsync(booking => booking.Status == "Pending", cancellationToken),
            recentBookings.Select(booking => new DashboardBookingDto(booking.VehicleBookingID,
                booking.Vehicle?.RegistrationNumber ?? string.Empty, booking.Purpose, booking.StartAt,
                booking.EndAt, booking.Status)).ToList()));
    }

    [HttpGet("reports")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Reports(CancellationToken cancellationToken)
    {
        var bookings = await context.VehicleBookings.AsNoTracking().Select(item => item.StartAt).ToListAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var monthly = Enumerable.Range(0, 12)
            .Select(offset => new DateTime(now.Year, now.Month, 1).AddMonths(-11 + offset))
            .Select(month => new MonthlyBookingReport(month.ToString("MMM yyyy"),
                bookings.Count(date => date.Year == month.Year && date.Month == month.Month))).ToList();
        var serviceCounts = await context.MaintenanceRecords.AsNoTracking().GroupBy(item => item.Title)
            .Select(group => new { Service = group.Key, Count = group.Count() }).ToListAsync(cancellationToken);
        return Ok(new ReportsViewModel
        {
            TotalVehicles = await context.Vehicles.CountAsync(cancellationToken),
            ActiveVehicles = await context.Vehicles.CountAsync(vehicle => vehicle.Status == "Active", cancellationToken),
            MaintenanceCount = await context.MaintenanceRecords.CountAsync(cancellationToken),
            FuelSpend = await context.FuelLogs.SumAsync(log => (decimal?)log.TotalCost, cancellationToken) ?? 0m,
            MonthlyBookings = monthly,
            PopularServices = serviceCounts.OrderByDescending(item => item.Count).Take(5)
                .Select(item => new ServiceReport(item.Service, item.Count)).ToList()
        });
    }
}

public sealed record DashboardDto(int TotalVehicles, int ActiveVehicles, int MaintenanceCount,
    int PendingBookings, IReadOnlyList<DashboardBookingDto> RecentBookings);
public sealed record DashboardBookingDto(int BookingId, string RegistrationNumber, string Purpose,
    DateTime StartAt, DateTime EndAt, string Status);