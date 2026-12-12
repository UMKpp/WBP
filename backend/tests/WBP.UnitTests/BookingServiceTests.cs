using Moq;
using WBP.Application.Bookings;
using WBP.Domain.Entities;
using WBP.Domain.Enums;

namespace WBP.UnitTests;

[TestClass]
public class BookingServiceTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 12, 8, 0, 0, DateTimeKind.Utc);
    private readonly Guid userId = Guid.NewGuid();
    private readonly Guid resourceId = Guid.NewGuid();
    private readonly Mock<IBookingStore> store = new();
    private readonly Mock<TimeProvider> clock = new();

    [TestInitialize]
    public void Initialize()
    {
        clock.Setup(time => time.GetUtcNow()).Returns(new DateTimeOffset(NowUtc));
        store.Setup(repository => repository.WriteAsync(It.IsAny<Func<Task<BookingDetails>>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<Task<BookingDetails>> write, CancellationToken cancellationToken) => write());
        store.Setup(repository => repository.GetPolicyAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new Policy
        {
            MaximumRoomBookingDurationInMinutes = 240,
            MaximumDeskBookingDurationInMinutes = 480,
            MaximumDaysAheadToBook = 30,
            MaximumActiveBookings = 1,
            ApprovalCapacityThreshold = 10
        });
    }

    [TestMethod]
    [DataRow(ResourceType.Room, 10, BookingStatus.Approved)]
    [DataRow(ResourceType.Room, 11, BookingStatus.Pending)]
    [DataRow(ResourceType.Desk, 11, BookingStatus.Approved)]
    public async Task OnlyRoomsAboveTheThresholdStartPending(ResourceType type, int capacity, BookingStatus expectedStatus)
    {
        SetResource(type, capacity);
        var service = new BookingService(store.Object, clock.Object);
        var duration = type == ResourceType.Room ? 240 : 480;
        var start = NowUtc.AddDays(30);
        var request = new SaveBookingRequest(resourceId, start, start.AddMinutes(duration));

        var booking = await service.CreateAsync(userId, request, CancellationToken.None);

        Assert.AreEqual(expectedStatus, booking.Status);
        store.Verify(repository => repository.AddBooking(It.Is<Booking>(value =>
            value.Id == booking.Id && value.UserId == userId)), Times.Once);
        store.Verify(repository => repository.AddAuditLog(It.Is<BookingAuditLog>(entry =>
            entry.BookingId == booking.Id && entry.Action == "Created" && entry.ChangedAtUtc == NowUtc)), Times.Once);
    }

    [TestMethod]
    public async Task NonUtcTimestampsAreRejectedBeforeDatabaseValidation()
    {
        var service = new BookingService(store.Object, clock.Object);
        var unspecifiedStart = DateTime.SpecifyKind(NowUtc.AddHours(1), DateTimeKind.Unspecified);
        var request = new SaveBookingRequest(resourceId, unspecifiedStart, NowUtc.AddHours(2));

        var exception = await Assert.ThrowsExactlyAsync<BookingException>(
            () => service.CreateAsync(userId, request, CancellationToken.None));

        Assert.AreEqual(BookingError.InvalidRequest, exception.Error);
        store.Verify(repository => repository.FindResourceAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task UpdateIgnoresTheOriginalBookingWhenCheckingLimitsAndOverlap()
    {
        SetResource(ResourceType.Room, capacity: 11);
        var service = new BookingService(store.Object, clock.Object);
        var start = NowUtc.AddHours(1);
        var end = start.AddHours(1);
        var existing = new Booking
        {
            Id = Guid.NewGuid(), UserId = userId, ResourceId = resourceId,
            StartTimeUtc = start, EndTimeUtc = end, Status = BookingStatus.Approved
        };
        store.Setup(repository => repository.FindOwnedBookingAsync(userId, existing.Id, true, CancellationToken.None))
            .ReturnsAsync(existing);

        var updated = await service.UpdateAsync(userId, existing.Id,
            new SaveBookingRequest(resourceId, start, end), CancellationToken.None);

        Assert.AreEqual(BookingStatus.Pending, updated.Status);
        store.Verify(repository => repository.CountActiveBookingsAsync(userId, existing.Id, NowUtc, CancellationToken.None),
            Times.Once);
        store.Verify(repository => repository.HasOverlapAsync(resourceId, existing.Id, start, end, CancellationToken.None),
            Times.Once);
        store.Verify(repository => repository.AddAuditLog(It.Is<BookingAuditLog>(entry =>
            entry.Action == "Updated" && entry.PreviousValues!.Contains("Approved") && entry.NewValues!.Contains("Pending"))),
            Times.Once);
    }

    [TestMethod]
    public async Task ActiveBookingLimitBlocksNewReservationWithoutAddingAnAuditEntry()
    {
        SetResource(ResourceType.Desk, capacity: 1);
        store.Setup(repository => repository.CountActiveBookingsAsync(userId, null, NowUtc, CancellationToken.None))
            .ReturnsAsync(1);
        var service = new BookingService(store.Object, clock.Object);
        var request = new SaveBookingRequest(resourceId, NowUtc.AddHours(1), NowUtc.AddHours(2));

        var exception = await Assert.ThrowsExactlyAsync<BookingException>(
            () => service.CreateAsync(userId, request, CancellationToken.None));

        Assert.AreEqual(BookingError.Conflict, exception.Error);
        store.Verify(repository => repository.AddAuditLog(It.IsAny<BookingAuditLog>()), Times.Never);
    }

    [TestMethod]
    public async Task CompletedBookingCannotBeCancelled()
    {
        var service = new BookingService(store.Object, clock.Object);
        var completed = new Booking
        {
            Id = Guid.NewGuid(), UserId = userId, ResourceId = resourceId,
            StartTimeUtc = NowUtc.AddHours(-2), EndTimeUtc = NowUtc.AddHours(-1), Status = BookingStatus.Completed
        };
        store.Setup(repository => repository.FindOwnedBookingAsync(userId, completed.Id, true, CancellationToken.None))
            .ReturnsAsync(completed);

        var exception = await Assert.ThrowsExactlyAsync<BookingException>(
            () => service.CancelAsync(userId, completed.Id, CancellationToken.None));

        Assert.AreEqual(BookingError.Conflict, exception.Error);
        Assert.AreEqual(BookingStatus.Completed, completed.Status);
        store.Verify(repository => repository.AddAuditLog(It.IsAny<BookingAuditLog>()), Times.Never);
    }

    private void SetResource(ResourceType type, int capacity) =>
        store.Setup(repository => repository.FindResourceAsync(resourceId, CancellationToken.None))
            .ReturnsAsync(new Resource { Id = resourceId, Name = "Test resource", Type = type, Capacity = capacity, IsActive = true });
}
