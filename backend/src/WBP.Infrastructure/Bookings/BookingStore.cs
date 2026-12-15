using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WBP.Application.Administration;
using WBP.Application.Bookings;
using WBP.Domain.Entities;
using WBP.Domain.Enums;
using WBP.Infrastructure.Administration;
using WBP.Infrastructure.Persistence;

namespace WBP.Infrastructure.Bookings;

public sealed class BookingStore(ApplicationDbContext database) : IBookingStore
{
    public Task<PageResult<UpcomingBookingDetails>> ListUpcomingBookingsAsync(PageQuery query, DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var bookingOwners = from assignment in database.UserRoles
            join role in database.Roles on assignment.RoleId equals role.Id
            where role.Name == WbpRoles.Employee || role.Name == WbpRoles.Manager
            select assignment.UserId;

        var upcoming = from booking in database.Bookings.AsNoTracking()
            join user in database.Users on booking.UserId equals user.Id
            where booking.StartTimeUtc >= nowUtc && bookingOwners.Contains(user.Id) &&
                (booking.Status == BookingStatus.Pending || booking.Status == BookingStatus.Approved)
            orderby booking.StartTimeUtc, booking.Id
            select new UpcomingBookingDetails(booking.Id, user.FullName, booking.Resource.Name, booking.Resource.Type,
                booking.Resource.Floor.Office.Name, booking.Resource.Floor.FloorNumber, booking.StartTimeUtc,
                booking.EndTimeUtc, booking.Status);

        return DatabasePage.ReadAsync(upcoming, query, cancellationToken);
    }

    private const int SqliteTriggerConstraint = 1811;
    private const int SqliteBusy = 5;
    private const int SqliteLocked = 6;
    private const string OverlapTriggerMessage = "Booking overlaps an existing reservation.";

    public async Task<T> WriteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        try
        {
            // SQLite starts a write transaction before any booking checks.
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var result = await operation();
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqliteException sqlite &&
            sqlite.SqliteExtendedErrorCode == SqliteTriggerConstraint &&
            sqlite.Message.Contains(OverlapTriggerMessage, StringComparison.Ordinal))
        {
            database.ChangeTracker.Clear();
            throw new BookingException(BookingError.Conflict, BookingService.OverlapMessage);
        }
        catch (Exception exception) when (IsDatabaseLocked(exception))
        {
            database.ChangeTracker.Clear();
            throw new BookingException(BookingError.Conflict, "Another database update is in progress. Try again.");
        }
    }

    public Task<Resource?> FindResourceAsync(Guid resourceId, CancellationToken cancellationToken) =>
        database.Resources.AsNoTracking().SingleOrDefaultAsync(resource => resource.Id == resourceId, cancellationToken);

    public Task<Policy?> GetPolicyAsync(CancellationToken cancellationToken) =>
        database.Policies.AsNoTracking().SingleOrDefaultAsync(cancellationToken);

    public Task<Booking?> FindOwnedBookingAsync(Guid userId, Guid bookingId, bool trackChanges,
        CancellationToken cancellationToken)
    {
        var bookings = trackChanges ? database.Bookings.AsTracking() : database.Bookings.AsNoTracking();
        return bookings.Include(booking => booking.Resource)
            .SingleOrDefaultAsync(booking => booking.UserId == userId && booking.Id == bookingId, cancellationToken);
    }

    public async Task<BookingPage> ListOwnedBookingsAsync(Guid userId, BookingListQuery query, bool isHistory,
        DateTime nowUtc, CancellationToken cancellationToken)
    {
        var bookings = database.Bookings.AsNoTracking().Where(booking => booking.UserId == userId);
        bookings = isHistory
            ? bookings.Where(booking => booking.EndTimeUtc <= nowUtc ||
                (booking.Status != BookingStatus.Pending && booking.Status != BookingStatus.Approved))
            : bookings.Where(booking => booking.EndTimeUtc > nowUtc &&
                (booking.Status == BookingStatus.Pending || booking.Status == BookingStatus.Approved));
        if (query.Status is BookingStatus status)
        {
            bookings = bookings.Where(booking => booking.Status == status);
        }

        var totalCount = await bookings.CountAsync(cancellationToken);
        var orderedBookings = isHistory
            ? bookings.OrderByDescending(booking => booking.StartTimeUtc)
            : bookings.OrderBy(booking => booking.StartTimeUtc);
        var items = await orderedBookings.ThenBy(booking => booking.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(booking => new BookingDetails(booking.Id, booking.ResourceId, booking.Resource.Name,
                booking.StartTimeUtc, booking.EndTimeUtc, booking.Status) { RecurrenceId = booking.RecurrenceId }).ToListAsync(cancellationToken);
        return new BookingPage(items, query.Page, query.PageSize, totalCount);
    }

    public Task<bool> HasElapsedApprovedBookingsAsync(Guid userId, DateTime nowUtc, CancellationToken cancellationToken) =>
        ElapsedApprovedBookings(userId, nowUtc).AnyAsync(cancellationToken);

    public Task<List<Booking>> ListElapsedApprovedBookingsAsync(Guid userId, DateTime nowUtc,
        CancellationToken cancellationToken) => ElapsedApprovedBookings(userId, nowUtc).ToListAsync(cancellationToken);

    public Task<int> CountActiveBookingsAsync(Guid userId, Guid? excludedBookingId, DateTime nowUtc,
        CancellationToken cancellationToken) => BlockingBookings()
        .CountAsync(booking => booking.UserId == userId && booking.Id != excludedBookingId &&
            booking.EndTimeUtc > nowUtc, cancellationToken);

    public Task<bool> HasOverlapAsync(Guid resourceId, Guid? excludedBookingId, DateTime startTimeUtc,
        DateTime endTimeUtc, CancellationToken cancellationToken) => BlockingBookings()
        .AnyAsync(booking => booking.ResourceId == resourceId && booking.Id != excludedBookingId &&
            booking.StartTimeUtc < endTimeUtc && booking.EndTimeUtc > startTimeUtc, cancellationToken);

    public Task<List<AvailabilityResource>> ListAvailabilityResourcesAsync(AvailabilityQuery query,
        CancellationToken cancellationToken)
    {
        var resources = database.Resources.AsNoTracking().Where(resource => resource.IsActive);
        if (query.OfficeId is Guid officeId)
        {
            resources = resources.Where(resource => resource.Floor.OfficeId == officeId);
        }
        if (query.Type is ResourceType type)
        {
            resources = resources.Where(resource => resource.Type == type);
        }
        if (query.MinimumCapacity is int minimumCapacity)
        {
            resources = resources.Where(resource => resource.Capacity >= minimumCapacity);
        }

        var amenityIds = query.AmenityIds.Distinct().ToArray();
        if (amenityIds.Length > 0)
        {
            resources = resources.Where(resource => resource.ResourceAmenities
                .Count(link => amenityIds.Contains(link.AmenityId)) == amenityIds.Length);
        }

        return resources.OrderBy(resource => resource.Name).ThenBy(resource => resource.Id)
            .Select(resource => new AvailabilityResource(resource.Id, resource.Name, resource.Type, resource.Capacity,
                resource.Floor.OfficeId, resource.FloorId, resource.ResourceAmenities.OrderBy(link => link.Amenity.Name)
                    .ThenBy(link => link.AmenityId).Select(link => new AvailabilityAmenity(link.AmenityId, link.Amenity.Name))
                    .ToList())).ToListAsync(cancellationToken);
    }

    public Task<List<ReservedTime>> ListReservedTimesAsync(Guid[] resourceIds, DateTime startTimeUtc, DateTime endTimeUtc,
        CancellationToken cancellationToken) => BlockingBookings()
        .Where(booking => resourceIds.Contains(booking.ResourceId) &&
            booking.StartTimeUtc < endTimeUtc && booking.EndTimeUtc > startTimeUtc)
        .Select(booking => new ReservedTime(booking.ResourceId, booking.StartTimeUtc, booking.EndTimeUtc))
        .ToListAsync(cancellationToken);

    public Task<Booking?> FindTeamBookingAsync(Guid managerId, Guid bookingId, CancellationToken cancellationToken) =>
        TeamBookings(managerId).Include(booking => booking.Resource)
            .SingleOrDefaultAsync(booking => booking.Id == bookingId, cancellationToken);

    public Task<bool> HasElapsedTeamApprovedBookingsAsync(Guid managerId, DateTime nowUtc, CancellationToken cancellationToken) =>
        TeamBookings(managerId).AnyAsync(booking => booking.Status == BookingStatus.Approved && booking.EndTimeUtc <= nowUtc,
            cancellationToken);

    public Task<List<Booking>> ListElapsedTeamApprovedBookingsAsync(Guid managerId, DateTime nowUtc,
        CancellationToken cancellationToken) =>
        TeamBookings(managerId).Where(booking => booking.Status == BookingStatus.Approved && booking.EndTimeUtc <= nowUtc)
            .ToListAsync(cancellationToken);

    public async Task<TeamBookingPage> ListTeamBookingsAsync(Guid managerId, BookingListQuery query,
        CancellationToken cancellationToken)
    {
        var bookings = TeamBookings(managerId).AsNoTracking();
        if (query.Status is BookingStatus status)
        {
            bookings = bookings.Where(booking => booking.Status == status);
        }

        var totalCount = await bookings.CountAsync(cancellationToken);
        var items = await (from booking in bookings
            join user in database.Users on booking.UserId equals user.Id
            orderby booking.StartTimeUtc descending, booking.Id
            select new TeamBookingDetails(new BookingDetails(booking.Id, booking.ResourceId, booking.Resource.Name,
                booking.StartTimeUtc, booking.EndTimeUtc, booking.Status) { RecurrenceId = booking.RecurrenceId },
                user.Id, user.FullName, user.TeamId!.Value))
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);
        return new TeamBookingPage(items, query.Page, query.PageSize, totalCount);
    }

    public async Task<List<Guid>> FindTeamApproversAsync(Guid userId, CancellationToken cancellationToken)
    {
        var team = await database.Users.Where(user => user.Id == userId && user.TeamId != null)
            .Select(user => new { user.TeamId, user.Team!.ManagerId }).SingleOrDefaultAsync(cancellationToken);
        if (team?.TeamId == DatabaseSeed.DevelopmentTeamId)
        {
            return await DefaultTeamManagerIds().Where(managerId => managerId != userId).ToListAsync(cancellationToken);
        }

        return team?.ManagerId is Guid managerId && managerId != userId ? [managerId] : [];
    }

    public async Task<BookingRecurrence?> FindRecurrenceAsync(Guid recurrenceId, CancellationToken cancellationToken) =>
        await database.BookingRecurrences.FindAsync([recurrenceId], cancellationToken);

    public async Task<BookingAuditPage> ListAuditAsync(Guid bookingId, Guid? ownerId, AuditListQuery query,
        CancellationToken cancellationToken)
    {
        if (!await database.Bookings.AnyAsync(booking => booking.Id == bookingId &&
            (ownerId == null || booking.UserId == ownerId), cancellationToken))
        {
            throw new BookingException(BookingError.NotFound, "Booking not found.");
        }

        var entries = database.BookingAuditLogs.AsNoTracking().Where(entry => entry.BookingId == bookingId);
        var totalCount = await entries.CountAsync(cancellationToken);
        var items = await entries.OrderBy(entry => entry.ChangedAtUtc).ThenBy(entry => entry.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(entry => new BookingAuditDetails(entry.Id, entry.BookingId, entry.ChangedByUserId, entry.Action,
                entry.PreviousValues, entry.NewValues, entry.ChangedAtUtc)).ToListAsync(cancellationToken);
        return new BookingAuditPage(items, query.Page, query.PageSize, totalCount);
    }

    private IQueryable<Booking> TeamBookings(Guid managerId)
    {
        var isDefaultTeamManager = DefaultTeamManagerIds().Where(id => id == managerId);
        return database.Bookings.Where(booking => database.Users.Any(user =>
            user.Id == booking.UserId && user.TeamId != null &&
            (user.TeamId == DatabaseSeed.DevelopmentTeamId
                ? isDefaultTeamManager.Any()
                : user.Team!.ManagerId == managerId)));
    }

    private IQueryable<Guid> DefaultTeamManagerIds() =>
        from user in database.Users
        join assignment in database.UserRoles on user.Id equals assignment.UserId
        join role in database.Roles on assignment.RoleId equals role.Id
        where user.TeamId == DatabaseSeed.DevelopmentTeamId && role.Name == WbpRoles.Manager
        select user.Id;

    public void AddRecurrence(BookingRecurrence recurrence) => database.BookingRecurrences.Add(recurrence);
    public void AddNotification(Notification notification) => database.Notifications.Add(notification);


    public void AddBooking(Booking booking) => database.Bookings.Add(booking);
    public void AddAuditLog(BookingAuditLog auditLog) => database.BookingAuditLogs.Add(auditLog);

    private static bool IsDatabaseLocked(Exception exception)
    {
        var sqlite = exception as SqliteException ?? (exception as DbUpdateException)?.InnerException as SqliteException;
        return sqlite?.SqliteErrorCode is SqliteBusy or SqliteLocked;
    }

    private IQueryable<Booking> BlockingBookings() =>
        database.Bookings.Where(booking => booking.Status == BookingStatus.Pending || booking.Status == BookingStatus.Approved);

    private IQueryable<Booking> ElapsedApprovedBookings(Guid userId, DateTime nowUtc) =>
        database.Bookings.Where(booking => booking.UserId == userId && booking.Status == BookingStatus.Approved &&
            booking.EndTimeUtc <= nowUtc);
}
