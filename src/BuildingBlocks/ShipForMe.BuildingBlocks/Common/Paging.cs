using Microsoft.EntityFrameworkCore;

namespace ShipForMe.BuildingBlocks.Common;

public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(Total / (double)PageSize);
}

public static class Paging
{
    public const int MaxPageSize = 100;

    public static (int Page, int PageSize) Normalize(int? page, int? pageSize)
    {
        var p = Math.Max(page ?? 1, 1);
        var s = Math.Clamp(pageSize ?? 20, 1, MaxPageSize);
        return (p, s);
    }

    public static async Task<PagedResult<T>> ToPagedAsync<T>(
        this IQueryable<T> query, int? page, int? pageSize, CancellationToken ct = default)
    {
        var (p, s) = Normalize(page, pageSize);
        var total = await query.CountAsync(ct);
        var items = await query.Skip((p - 1) * s).Take(s).ToListAsync(ct);
        return new PagedResult<T>(items, total, p, s);
    }

    public static async Task<PagedResult<TOut>> ToPagedAsync<T, TOut>(
        this IQueryable<T> query, Func<T, TOut> map, int? page, int? pageSize, CancellationToken ct = default)
    {
        var result = await query.ToPagedAsync(page, pageSize, ct);
        return new PagedResult<TOut>(result.Items.Select(map).ToList(), result.Total, result.Page, result.PageSize);
    }
}
