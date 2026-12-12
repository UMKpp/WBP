using Microsoft.EntityFrameworkCore;
using WBP.Application.Administration;

namespace WBP.Infrastructure.Administration;

internal static class DatabasePage
{
    internal static async Task<PageResult<T>> ReadAsync<T>(IQueryable<T> query, PageQuery page,
        CancellationToken cancellationToken)
    {
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query.Skip((page.Page - 1) * page.PageSize).Take(page.PageSize).ToListAsync(cancellationToken);
        return new PageResult<T>(items, page.Page, page.PageSize, totalCount);
    }
}
