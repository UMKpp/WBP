using System.Text.Json;
using WBP.Application.Administration;
using WBP.Domain.Entities;
using WBP.Domain.Enums;

namespace WBP.Application.Bookings;

public sealed class BookingService(IBookingStore store, TimeProvider clock)
{
    public const string OverlapMessage = "The resource is already booked during the requested period.";

    public Task<PageResult<UpcomingBookingDetails>> ListUpcomingBookingsAsync(PageQuery query, CancellationToken cancellationToken) =>
        store.ListUpcomingBookingsAsync(query, clock.GetUtcNow().UtcDateTime, cancellationToken);

    public async Task<IReadOnlyList<ResourceAvailability>> SearchAsync(AvailabilityQuery query,
        CancellationToken cancellationToken)
    {
        var start = query.DateUtc!.Value.ToDateTime(query.StartTimeUtc!.Value, DateTimeKind.Utc);
        var end = query.DateUtc.Value.ToDateTime(query.EndTimeUtc!.Value, DateTimeKind.Utc);
        if (start >= end)
        {
            throw new BookingException(BookingError.InvalidRequest, "Start time must be before end time on the selected UTC date.");
        }

        var resources = await store.ListAvailabilityResourcesAsync(query, cancellationToken);
        if (resources.Count == 0)
        {
            return [];
        }

        var resourceIds = resources.Select(resource => resource.Id).ToArray();
        var reservations = await store.ListReservedTimesAsync(resourceIds, start, end, cancellationToken);
        var reservationsByResource = reservations.ToLookup(reservation => reservation.ResourceId);

        return resources.Select(resource => new ResourceAvailability(resource,
            BuildAvailabilitySlots(start, end, reservationsByResource[resource.Id]))).ToList();
    }

    public async Task<RecurringBookingResult> CreateRecurringAsync(Guid userId, RecurringBookingRequest request,
        CancellationToken cancellationToken)
    {
        var start = request.StartTimeUtc!.Value;
        var end = request.EndTimeUtc!.Value;
        ValidateTimeRange(start, end);
        var policy = await store.GetPolicyAsync(cancellationToken)
            ?? throw new BookingException(BookingError.Conflict, "The booking policy is not configured.");
        var maximumOccurrences = Math.Min(policy.MaximumWeeklyRecurrenceOccurrences, BookingRecurrence.MaximumOccurrences);
        if (request.OccurrenceCount < 1 || request.OccurrenceCount > maximumOccurrences)
        {
            throw new BookingException(BookingError.InvalidRequest, $"Weekly bookings can have at most {maximumOccurrences} occurrences.");
        }

        var finalOffsetDays = (request.OccurrenceCount - 1) * 7;
        if (end > DateTime.MaxValue.AddDays(-finalOffsetDays))
        {
            throw new BookingException(BookingError.InvalidRequest, "The last occurrence exceeds the supported date range.");
        }

        var recurrenceId = Guid.NewGuid();
        var occurrences = new List<BookingOccurrence>();
        for (var occurrence = 0; occurrence < request.OccurrenceCount; occurrence++)
        {
            var occurrenceStart = start.AddDays(occurrence * 7);
            var occurrenceEnd = end.AddDays(occurrence * 7);
            var bookingRequest = new SaveBookingRequest(request.ResourceId, occurrenceStart, occurrenceEnd);
            try
            {
                var booking = await SaveAsync(userId, null, bookingRequest, cancellationToken, recurrenceId);
                occurrences.Add(new BookingOccurrence(occurrence + 1, occurrenceStart, occurrenceEnd, booking, null, null));
            }
            catch (BookingException exception)
            {
                occurrences.Add(new BookingOccurrence(occurrence + 1, occurrenceStart, occurrenceEnd, null,
                    exception.Error.ToString(), exception.Message));
            }
        }

        return new RecurringBookingResult(occurrences.Any(occurrence => occurrence.Booking is not null) ? recurrenceId : null,
            occurrences);
    }

    public async Task<TeamBookingPage> ListTeamAsync(Guid managerId, BookingListQuery query, CancellationToken cancellationToken)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (await store.HasElapsedTeamApprovedBookingsAsync(managerId, nowUtc, cancellationToken))
        {
            await store.WriteAsync(async () =>
            {
                var elapsedBookings = await store.ListElapsedTeamApprovedBookingsAsync(managerId, nowUtc, cancellationToken);
                foreach (var booking in elapsedBookings)
                {
                    CompleteBooking(booking, managerId, nowUtc);
                }
                return elapsedBookings.Count;
            }, cancellationToken);
        }

        return await store.ListTeamBookingsAsync(managerId, query, cancellationToken);
    }

    public Task<BookingDetails> DecideAsync(Guid managerId, Guid bookingId, BookingDecisionRequest request,
        CancellationToken cancellationToken) =>
        store.WriteAsync(async () =>
        {
            var booking = await store.FindTeamBookingAsync(managerId, bookingId, cancellationToken)
                ?? throw new BookingException(BookingError.NotFound, "Booking not found.");
            if (booking.UserId == managerId)
            {
                throw new BookingException(BookingError.Conflict, "You cannot decide on your own booking.");
            }

            var nowUtc = clock.GetUtcNow().UtcDateTime;
            if (booking.Status != BookingStatus.Pending || booking.StartTimeUtc <= nowUtc)
            {
                throw new BookingException(BookingError.Conflict, "Only pending bookings that have not started can be decided.");
            }

            if (request.Decision == ManagerDecision.Approve && !booking.Resource.IsActive)
            {
                throw new BookingException(BookingError.Conflict, "An inactive resource cannot be approved.");
            }

            var reason = request.Reason?.Trim();
            if (request.Decision == ManagerDecision.Reject && string.IsNullOrEmpty(reason))
            {
                throw new BookingException(BookingError.InvalidRequest, "Enter a reason for rejection.");
            }

            var previousValues = Snapshot(booking);
            booking.Status = request.Decision == ManagerDecision.Approve ? BookingStatus.Approved : BookingStatus.Rejected;
            RecordAudit(booking, managerId, booking.Status.ToString(), previousValues, nowUtc, reason);
            return GetDetails(booking);
        }, cancellationToken);

    public Task<BookingAuditPage> ListAuditAsync(Guid bookingId, Guid? ownerId, AuditListQuery query,
        CancellationToken cancellationToken) => store.ListAuditAsync(bookingId, ownerId, query, cancellationToken);


    public Task<BookingDetails> CreateAsync(Guid userId, SaveBookingRequest request, CancellationToken cancellationToken) =>
        SaveAsync(userId, null, request, cancellationToken);

    public Task<BookingDetails> UpdateAsync(Guid userId, Guid bookingId, SaveBookingRequest request,
        CancellationToken cancellationToken) => SaveAsync(userId, bookingId, request, cancellationToken);

    public Task<BookingDetails> CancelAsync(Guid userId, Guid bookingId, CancellationToken cancellationToken) =>
        store.WriteAsync(async () =>
        {
            var booking = await FindOwnedBookingAsync(userId, bookingId, cancellationToken);
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            EnsureBookingCanChange(booking, nowUtc);

            var previousValues = Snapshot(booking);
            booking.Status = BookingStatus.Cancelled;
            RecordAudit(booking, userId, "Cancelled", previousValues, nowUtc);
            return GetDetails(booking);
        }, cancellationToken);

    public async Task<BookingDetails> GetAsync(Guid userId, Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await FindOwnedBookingAsync(userId, bookingId, cancellationToken, trackChanges: false);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (booking.Status == BookingStatus.Approved && booking.EndTimeUtc <= nowUtc)
        {
            // Re-read the booking under the write lock before recording completion.
            return await store.WriteAsync(async () =>
            {
                var currentBooking = await FindOwnedBookingAsync(userId, bookingId, cancellationToken);
                if (currentBooking.Status == BookingStatus.Approved && currentBooking.EndTimeUtc <= nowUtc)
                {
                    CompleteBooking(currentBooking, userId, nowUtc);
                }
                return GetDetails(currentBooking);
            }, cancellationToken);
        }

        return GetDetails(booking);
    }

    public async Task<BookingPage> ListAsync(Guid userId, BookingListQuery query, bool isHistory,
        CancellationToken cancellationToken)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (await store.HasElapsedApprovedBookingsAsync(userId, nowUtc, cancellationToken))
        {
            await store.WriteAsync(async () =>
            {
                var elapsedBookings = await store.ListElapsedApprovedBookingsAsync(userId, nowUtc, cancellationToken);
                foreach (var booking in elapsedBookings)
                {
                    CompleteBooking(booking, userId, nowUtc);
                }
                return elapsedBookings.Count;
            }, cancellationToken);
        }

        return await store.ListOwnedBookingsAsync(userId, query, isHistory, nowUtc, cancellationToken);
    }

    private Task<BookingDetails> SaveAsync(Guid userId, Guid? bookingId, SaveBookingRequest request,
        CancellationToken cancellationToken, Guid? recurrenceId = null) =>
        store.WriteAsync(async () =>
        {
            var start = request.StartTimeUtc!.Value;
            var end = request.EndTimeUtc!.Value;
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var booking = bookingId is Guid existingId
                ? await FindOwnedBookingAsync(userId, existingId, cancellationToken)
                : new Booking { Id = Guid.NewGuid(), UserId = userId };
            if (bookingId is not null)
            {
                EnsureBookingCanChange(booking, nowUtc);
            }

            ValidateTimeRange(start, end);
            if (start < nowUtc)
            {
                throw new BookingException(BookingError.InvalidRequest, "A booking cannot start in the past.");
            }

            var resource = await store.FindResourceAsync(request.ResourceId!.Value, cancellationToken);
            if (resource is null || !resource.IsActive)
            {
                throw new BookingException(BookingError.InvalidRequest, "Select an existing active resource.");
            }

            var policy = await store.GetPolicyAsync(cancellationToken)
                ?? throw new BookingException(BookingError.Conflict, "The booking policy is not configured.");
            var maximumDuration = resource.Type == ResourceType.Room
                ? policy.MaximumRoomBookingDurationInMinutes : policy.MaximumDeskBookingDurationInMinutes;
            if (end - start > TimeSpan.FromMinutes(maximumDuration))
            {
                throw new BookingException(BookingError.InvalidRequest, $"This resource can be booked for at most {maximumDuration} minutes.");
            }
            if ((start - nowUtc).TotalDays > policy.MaximumDaysAheadToBook)
            {
                throw new BookingException(BookingError.InvalidRequest, "The booking starts beyond the advance booking limit.");
            }

            var activeCount = await store.CountActiveBookingsAsync(userId, bookingId, nowUtc, cancellationToken);
            if (activeCount >= policy.MaximumActiveBookings)
            {
                throw new BookingException(BookingError.Conflict, "The active booking limit has been reached.");
            }
            if (await store.HasOverlapAsync(resource.Id, bookingId, start, end, cancellationToken))
            {
                throw new BookingException(BookingError.Conflict, OverlapMessage);
            }

            var previousValues = bookingId is null ? null : Snapshot(booking);
            booking.ResourceId = resource.Id;
            booking.StartTimeUtc = start;
            booking.EndTimeUtc = end;
            booking.Status = resource.Type == ResourceType.Room && resource.Capacity > policy.ApprovalCapacityThreshold
                ? BookingStatus.Pending : BookingStatus.Approved;

            if (recurrenceId is Guid groupId)
            {
                var recurrence = await store.FindRecurrenceAsync(groupId, cancellationToken);
                if (recurrence is null)
                {
                    recurrence = new BookingRecurrence { Id = groupId, UserId = userId };
                    store.AddRecurrence(recurrence);
                }
                recurrence.OccurrenceCount++;
                booking.RecurrenceId = groupId;
            }

            if (bookingId is null)
            {
                store.AddBooking(booking);
            }
            RecordAudit(booking, userId, bookingId is null ? "Created" : "Updated", previousValues, nowUtc);
            if (booking.Status == BookingStatus.Pending)
            {
                var approverIds = await store.FindTeamApproversAsync(userId, cancellationToken);
                foreach (var recipientId in approverIds)
                {
                    Notify(recipientId, booking.Id, "A team booking is awaiting your approval.", nowUtc);
                }
            }
            return new BookingDetails(booking.Id, resource.Id, resource.Name, start, end, booking.Status)
                { RecurrenceId = booking.RecurrenceId };
        }, cancellationToken);

    private async Task<Booking> FindOwnedBookingAsync(Guid userId, Guid bookingId, CancellationToken cancellationToken,
        bool trackChanges = true) =>
        await store.FindOwnedBookingAsync(userId, bookingId, trackChanges, cancellationToken)
        ?? throw new BookingException(BookingError.NotFound, "Booking not found.");

    private static void EnsureBookingCanChange(Booking booking, DateTime nowUtc)
    {
        if (booking.StartTimeUtc <= nowUtc || booking.Status is not (BookingStatus.Pending or BookingStatus.Approved))
        {
            throw new BookingException(BookingError.Conflict, "Only pending or approved bookings that have not started can be changed.");
        }
    }

    private void CompleteBooking(Booking booking, Guid userId, DateTime nowUtc)
    {
        var previousValues = Snapshot(booking);
        booking.Status = BookingStatus.Completed;
        RecordAudit(booking, userId, "Completed", previousValues, nowUtc);
    }

    private void RecordAudit(Booking booking, Guid userId, string action, string? previousValues, DateTime nowUtc,
        string? reason = null)
    {
        store.AddAuditLog(new BookingAuditLog
        {
            BookingId = booking.Id,
            ChangedByUserId = userId,
            Action = action,
            PreviousValues = previousValues,
            NewValues = Snapshot(booking, reason),
            ChangedAtUtc = nowUtc
        });
        var message = $"Your booking was {action.ToLowerInvariant()}.";
        if (!string.IsNullOrWhiteSpace(reason))
        {
            message = $"{message} {reason}";
        }
        Notify(booking.UserId, booking.Id, message, nowUtc);
    }

    private void Notify(Guid recipientId, Guid bookingId, string message, DateTime nowUtc) =>
        store.AddNotification(new Notification
        {
            UserId = recipientId, BookingId = bookingId, Message = message, CreatedAtUtc = nowUtc
        });

    private static string Snapshot(Booking booking, string? reason = null) => JsonSerializer.Serialize(new
    {
        booking.ResourceId,
        booking.StartTimeUtc,
        booking.EndTimeUtc,
        booking.RecurrenceId,
        Status = booking.Status.ToString(),
        Reason = reason
    }, JsonSerializerOptions.Web);

    private static BookingDetails GetDetails(Booking booking) =>
        new(booking.Id, booking.ResourceId, booking.Resource.Name, booking.StartTimeUtc, booking.EndTimeUtc, booking.Status)
        { RecurrenceId = booking.RecurrenceId };

    private static void ValidateTimeRange(DateTime start, DateTime end)
    {
        if (start.Kind != DateTimeKind.Utc || end.Kind != DateTimeKind.Utc)
        {
            throw new BookingException(BookingError.InvalidRequest, "Use UTC timestamps with the Z suffix.");
        }
        if (start >= end)
        {
            throw new BookingException(BookingError.InvalidRequest, "Start time must be before end time.");
        }
    }

    private static List<AvailabilitySlot> BuildAvailabilitySlots(DateTime start, DateTime end,
        IEnumerable<ReservedTime> reservations)
    {
        var slots = new List<AvailabilitySlot>();
        var cursor = start;
        foreach (var reservation in reservations.OrderBy(reservation => reservation.StartTimeUtc))
        {
            var reservedStart = reservation.StartTimeUtc < start ? start : reservation.StartTimeUtc;
            var reservedEnd = reservation.EndTimeUtc > end ? end : reservation.EndTimeUtc;
            if (reservedEnd <= cursor)
            {
                continue;
            }

            if (reservedStart > cursor)
            {
                slots.Add(new AvailabilitySlot(cursor, reservedStart, IsAvailable: true));
            }

            if (slots.Count > 0 && !slots[^1].IsAvailable)
            {
                slots[^1] = slots[^1] with { EndTimeUtc = reservedEnd };
            }
            else
            {
                slots.Add(new AvailabilitySlot(reservedStart, reservedEnd, IsAvailable: false));
            }
            cursor = reservedEnd;
        }

        if (cursor < end)
        {
            slots.Add(new AvailabilitySlot(cursor, end, IsAvailable: true));
        }
        return slots;
    }
}
