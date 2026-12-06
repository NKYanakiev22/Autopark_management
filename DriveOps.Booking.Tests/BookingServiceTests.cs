using DriveOps.Services;
using Moq;
using Xunit;

namespace DriveOps.Booking.Tests;

public class BookingServiceTests
{
    private static readonly DateTime Now = new(2030, 1, 15, 12, 0, 0, DateTimeKind.Utc);
    private readonly Mock<IBookingAvailability> availability = new(MockBehavior.Strict);

    [Fact]
    public void IsPeriodValid_FuturePeriod_ReturnsTrue()
    {
        var service = new BookingService(availability.Object);

        Assert.True(service.IsPeriodValid(Now.AddHours(1), Now.AddHours(2), Now));
        availability.VerifyNoOtherCalls();
    }

    [Fact]
    public void IsPeriodValid_StartOneTickAfterNow_ReturnsTrue()
    {
        var service = new BookingService(availability.Object);

        Assert.True(service.IsPeriodValid(Now.AddTicks(1), Now.AddTicks(2), Now));
        availability.VerifyNoOtherCalls();
    }

    [Fact]
    public void IsPeriodValid_StartAtNow_ReturnsFalse()
    {
        var service = new BookingService(availability.Object);

        Assert.False(service.IsPeriodValid(Now, Now.AddHours(1), Now));
        availability.VerifyNoOtherCalls();
    }

    [Fact]
    public void IsPeriodValid_StartBeforeNow_ReturnsFalse()
    {
        var service = new BookingService(availability.Object);

        Assert.False(service.IsPeriodValid(Now.AddTicks(-1), Now.AddHours(1), Now));
        availability.VerifyNoOtherCalls();
    }

    [Fact]
    public void IsPeriodValid_EndEqualsStart_ReturnsFalse()
    {
        var service = new BookingService(availability.Object);
        var start = Now.AddHours(1);

        Assert.False(service.IsPeriodValid(start, start, Now));
        availability.VerifyNoOtherCalls();
    }

    [Fact]
    public void IsPeriodValid_EndBeforeStart_ReturnsFalse()
    {
        var service = new BookingService(availability.Object);

        Assert.False(service.IsPeriodValid(Now.AddHours(2), Now.AddHours(1), Now));
        availability.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HasConflictAsync_ForwardsArgumentsAndReturnsAvailabilityResult(bool conflict)
    {
        var start = Now.AddHours(1);
        var end = Now.AddHours(2);
        availability.Setup(item => item.HasConflictAsync(42, start, end)).ReturnsAsync(conflict);
        var service = new BookingService(availability.Object);

        Assert.Equal(conflict, await service.HasConflictAsync(42, start, end));
        availability.Verify(item => item.HasConflictAsync(42, start, end), Times.Once);
        availability.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task HasConflictAsync_AvailabilityFails_PropagatesException()
    {
        var start = Now.AddHours(1);
        var end = Now.AddHours(2);
        var error = new InvalidOperationException("Availability unavailable");
        availability.Setup(item => item.HasConflictAsync(7, start, end)).ThrowsAsync(error);
        var service = new BookingService(availability.Object);

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.HasConflictAsync(7, start, end));

        Assert.Same(error, actual);
        availability.Verify(item => item.HasConflictAsync(7, start, end), Times.Once);
        availability.VerifyNoOtherCalls();
    }
}