namespace DriveOps.Services;

public interface IBookingAvailability
{
    Task<bool> HasConflictAsync(int vehicleId, DateTime startAt, DateTime endAt);
}