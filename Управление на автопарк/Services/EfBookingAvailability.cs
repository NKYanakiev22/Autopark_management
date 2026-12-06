using DriveOps.Data;
using Microsoft.EntityFrameworkCore;

namespace DriveOps.Services;

public sealed class EfBookingAvailability(ApplicationDbContext context) : IBookingAvailability
{
    public Task<bool> HasConflictAsync(int vehicleId, DateTime startAt, DateTime endAt) =>
        context.VehicleBookings.AnyAsync(booking =>
            booking.VehicleID == vehicleId &&
            booking.Status != "Cancelled" &&
            booking.StartAt < endAt &&
            startAt < booking.EndAt);
}