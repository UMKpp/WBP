using Moq;
using WBP.Application.Bookings;
using WBP.Application.Reports;
using WBP.Domain.Enums;

namespace WBP.UnitTests;

[TestClass]
public sealed class BookingReportTests
{
    [TestMethod]
    public async Task Utilization_ClipsReservationsAndIncludesUnusedCapacity()
    {
        var start = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = start.AddDays(1);
        var query = new BookingReportQuery { StartDateUtc = DateOnly.FromDateTime(start), EndDateUtc = DateOnly.FromDateTime(end) };
        var officeId = Guid.NewGuid();
        var roomId = Guid.NewGuid();
        var data = new UtilizationData(
            [new(roomId, officeId, "Colombo", ResourceType.Room), new(Guid.NewGuid(), officeId, "Colombo", ResourceType.Room)],
            [new(roomId, start.AddHours(-1), start.AddHours(1)), new(roomId, end.AddHours(-1), end.AddHours(1))]);
        var store = new Mock<IBookingReportStore>();
        store.Setup(value => value.ReadUtilizationAsync(query, start, end, default)).ReturnsAsync(data);

        var report = await new BookingReports(store.Object).UtilizationAsync(query, default);

        var row = report.Items.Single();
        Assert.AreEqual(2880.0, row.AvailableMinutes);
        Assert.AreEqual(120.0, row.BookedMinutes);
        Assert.AreEqual(4.17, row.UtilizationPercentage);
    }

    [TestMethod]
    public async Task Utilization_RejectsAnInvalidWindow()
    {
        var date = new DateOnly(2030, 1, 1);
        var query = new BookingReportQuery { StartDateUtc = date, EndDateUtc = date };
        var store = new Mock<IBookingReportStore>(MockBehavior.Strict);

        var error = await Assert.ThrowsExactlyAsync<BookingException>(() =>
            new BookingReports(store.Object).UtilizationAsync(query, default));

        Assert.AreEqual(BookingError.InvalidRequest, error.Error);
    }
}
