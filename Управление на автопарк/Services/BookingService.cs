namespace DriveOps.Services;

public sealed class BookingService(IBookingAvailability availability)
{
    public bool IsPeriodValid(DateTime startAt, DateTime endAt, DateTime now) =>
        startAt > now && endAt > startAt;

    public Task<bool> HasConflictAsync(int vehicleId, DateTime startAt, DateTime endAt) =>
        availability.HasConflictAsync(vehicleId, startAt, endAt);
}