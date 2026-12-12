using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace WBP.Infrastructure.Persistence;

public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, long>(
    timestamp => GetUtcTicks(timestamp),
    ticks => new DateTime(ticks, DateTimeKind.Utc))
{
    private static long GetUtcTicks(DateTime timestamp) =>
        timestamp.Kind == DateTimeKind.Utc
            ? timestamp.Ticks
            : throw new ArgumentException("Database timestamps must be UTC.", nameof(timestamp));
}
