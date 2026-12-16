using Moq;
using WBP.Application.Bookings;
using WBP.Domain.Entities;
using WBP.Domain.Enums;

namespace WBP.UnitTests;

[TestClass]
public sealed class BookingServiceTests
{
    private static readonly DateTime Now = new(2030, 1, 1, 9, 0, 0, DateTimeKind.Utc);
    private readonly Guid userId = Guid.NewGuid();
    private readonly Resource resource = new() { Id = Guid.NewGuid(), Name = "Test workspace", IsActive = true };
    private readonly Policy policy = new()
    {
        MaximumRoomBookingDurationInMinutes = 240, MaximumDeskBookingDurationInMinutes = 480,
        MaximumDaysAheadToBook = 30, MaximumActiveBookings = 5,
        ApprovalCapacityThreshold = 10, MaximumWeeklyRecurrenceOccurrences = 4
    };
    private readonly Mock<IBookingStore> store = new();
    private BookingService service = null!;

    [TestInitialize]
    public void SetUp()
    {
        var clock = new Mock<TimeProvider>();
        clock.Setup(value => value.GetUtcNow()).Returns(new DateTimeOffset(Now));
        store.Setup(value => value.WriteAsync(It.IsAny<Func<Task<BookingDetails>>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<Task<BookingDetails>> operation, CancellationToken _) => operation());
        store.Setup(value => value.FindResourceAsync(resource.Id, default)).ReturnsAsync(resource);
        store.Setup(value => value.GetPolicyAsync(default)).ReturnsAsync(policy);
        store.Setup(value => value.FindTeamApproversAsync(userId, default)).ReturnsAsync([]);
        resource.Type = ResourceType.Desk;
        service = new BookingService(store.Object, clock.Object);
    }

    [TestMethod]
    [DataRow(-1, 60, true, "past")]
    [DataRow(60, 0, true, "before end")]
    [DataRow(44640, 60, true, "advance")]
    [DataRow(60, 60, false, "active resource")]
    public async Task CreateBooking_RejectsInvalidResourceOrTime(int startOffset, int duration, bool isActive, string reason)
    {
        resource.IsActive = isActive;
        var start = Now.AddMinutes(startOffset);
        var request = new SaveBookingRequest(resource.Id, start, start.AddMinutes(duration));

        var error = await Assert.ThrowsExactlyAsync<BookingException>(() => service.CreateAsync(userId, request, default));

        Assert.AreEqual(BookingError.InvalidRequest, error.Error);
        StringAssert.Contains(error.Message, reason);
        store.Verify(value => value.AddBooking(It.IsAny<Booking>()), Times.Never);
    }

    [TestMethod]
    [DataRow(ResourceType.Room, 240, 4, true)]
    [DataRow(ResourceType.Room, 241, 4, false)]
    [DataRow(ResourceType.Desk, 480, 4, true)]
    [DataRow(ResourceType.Desk, 481, 4, false)]
    [DataRow(ResourceType.Desk, 60, 5, false)]
    public async Task CreateBooking_EnforcesDurationAndActiveBookingLimits(
        ResourceType type, int duration, int activeBookings, bool isAllowed)
    {
        resource.Type = type;
        store.Setup(value => value.CountActiveBookingsAsync(userId, null, Now, default)).ReturnsAsync(activeBookings);
        var start = Now.AddDays(30);
        var request = new SaveBookingRequest(resource.Id, start, start.AddMinutes(duration));

        if (isAllowed)
        {
            var booking = await service.CreateAsync(userId, request, default);
            Assert.AreEqual(request.EndTimeUtc, booking.EndTimeUtc);
            return;
        }

        var error = await Assert.ThrowsExactlyAsync<BookingException>(() => service.CreateAsync(userId, request, default));
        Assert.AreEqual(activeBookings == 5 ? BookingError.Conflict : BookingError.InvalidRequest, error.Error);
        StringAssert.Contains(error.Message, activeBookings == 5 ? "active booking limit" : "minutes");
    }

    [TestMethod]
    [DataRow(ResourceType.Room, 10, BookingStatus.Approved)]
    [DataRow(ResourceType.Room, 11, BookingStatus.Pending)]
    [DataRow(ResourceType.Desk, 1, BookingStatus.Approved)]
    public async Task CreateBooking_UsesRoomCapacityToDetermineInitialStatus(
        ResourceType type, int capacity, BookingStatus expectedStatus)
    {
        resource.Type = type;
        resource.Capacity = capacity;
        var request = new SaveBookingRequest(resource.Id, Now.AddHours(1), Now.AddHours(2));

        var booking = await service.CreateAsync(userId, request, default);

        Assert.AreEqual(expectedStatus, booking.Status);
    }

    [TestMethod]
    public async Task CreateBooking_RejectsOverlapBeforeWritingBooking()
    {
        var start = Now.AddHours(1);
        var end = start.AddHours(1);
        store.Setup(value => value.HasOverlapAsync(resource.Id, null, start, end, default)).ReturnsAsync(true);

        var error = await Assert.ThrowsExactlyAsync<BookingException>(() =>
            service.CreateAsync(userId, new SaveBookingRequest(resource.Id, start, end), default));

        Assert.AreEqual(BookingError.Conflict, error.Error);
        Assert.AreEqual(BookingService.OverlapMessage, error.Message);
        store.Verify(value => value.AddBooking(It.IsAny<Booking>()), Times.Never);
        store.Verify(value => value.AddAuditLog(It.IsAny<BookingAuditLog>()), Times.Never);
    }

    [TestMethod]
    public async Task UpdateBooking_ExcludesItselfAndRechecksApproval()
    {
        var start = Now.AddHours(1);
        var end = start.AddHours(1);
        var booking = new Booking
        {
            Id = Guid.NewGuid(), UserId = userId, StartTimeUtc = start, EndTimeUtc = end, Status = BookingStatus.Approved
        };
        resource.Type = ResourceType.Room;
        resource.Capacity = 12;
        store.Setup(value => value.FindOwnedBookingAsync(userId, booking.Id, true, default)).ReturnsAsync(booking);
        store.Setup(value => value.CountActiveBookingsAsync(userId, null, Now, default)).ReturnsAsync(5);

        var updated = await service.UpdateAsync(userId, booking.Id, new SaveBookingRequest(resource.Id, start, end), default);

        Assert.AreEqual(booking.Id, updated.Id);
        Assert.AreEqual(BookingStatus.Pending, updated.Status);
        store.Verify(value => value.CountActiveBookingsAsync(userId, booking.Id, Now, default), Times.Once);
        store.Verify(value => value.HasOverlapAsync(resource.Id, booking.Id, start, end, default), Times.Once);
    }

    [TestMethod]
    [DataRow(true, BookingStatus.Approved)]
    [DataRow(false, BookingStatus.Completed)]
    public async Task ChangeBooking_RejectsStartedOrCompletedBookings(bool hasStarted, BookingStatus status)
    {
        var booking = new Booking { Id = Guid.NewGuid(), StartTimeUtc = Now.AddHours(hasStarted ? -1 : 1), Status = status };
        store.Setup(value => value.FindOwnedBookingAsync(userId, booking.Id, true, default)).ReturnsAsync(booking);
        var request = new SaveBookingRequest(resource.Id, Now.AddHours(2), Now.AddHours(3));

        var updateError = await Assert.ThrowsExactlyAsync<BookingException>(() => service.UpdateAsync(userId, booking.Id, request, default));
        var cancelError = await Assert.ThrowsExactlyAsync<BookingException>(() => service.CancelAsync(userId, booking.Id, default));

        Assert.AreEqual(BookingError.Conflict, updateError.Error);
        Assert.AreEqual(BookingError.Conflict, cancelError.Error);
        Assert.AreEqual(status, booking.Status);
    }

    [TestMethod]
    public async Task CreateRecurringBooking_ReportsSuccessAndConflictOneWeekApart()
    {
        var start = Now.AddHours(1);
        var end = start.AddHours(1);
        store.Setup(value => value.HasOverlapAsync(resource.Id, null, start.AddDays(7), end.AddDays(7), default))
            .ReturnsAsync(true);

        var result = await service.CreateRecurringAsync(userId, new RecurringBookingRequest(resource.Id, start, end, 2), default);

        Assert.HasCount(2, result.Occurrences);
        Assert.IsNotNull(result.RecurrenceId);
        Assert.AreEqual(result.RecurrenceId, result.Occurrences[0].Booking?.RecurrenceId);
        Assert.AreEqual(start.AddDays(7), result.Occurrences[1].StartTimeUtc);
        Assert.AreEqual(end.AddDays(7), result.Occurrences[1].EndTimeUtc);
        Assert.IsNull(result.Occurrences[1].Booking);
        Assert.AreEqual(BookingError.Conflict.ToString(), result.Occurrences[1].Error);
        store.Verify(value => value.AddRecurrence(It.Is<BookingRecurrence>(item => item.OccurrenceCount == 1)), Times.Once);
    }

    [TestMethod]
    [DataRow(4, 5)]
    [DataRow(2, 3)]
    public async Task CreateRecurringBooking_RejectsCountsAboveThePolicy(int maximum, int requested)
    {
        policy.MaximumWeeklyRecurrenceOccurrences = maximum;
        var request = new RecurringBookingRequest(resource.Id, Now.AddHours(1), Now.AddHours(2), requested);

        var error = await Assert.ThrowsExactlyAsync<BookingException>(() => service.CreateRecurringAsync(userId, request, default));

        Assert.AreEqual(BookingError.InvalidRequest, error.Error);
        store.Verify(value => value.AddBooking(It.IsAny<Booking>()), Times.Never);
    }
}

