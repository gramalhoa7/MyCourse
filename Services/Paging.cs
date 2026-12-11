using Microsoft.EntityFrameworkCore;

namespace MyCourse.Services;

// Resposta padrão das listas paginadas. No JSON: { "total": 57, "page": 2, "pageSize": 20, "items": [...] }
public record PagedResult<T>(int Total, int Page, int PageSize, IReadOnlyList<T> Items)
{
    // Troca o formato dos itens mantendo os números da página (útil depois de carregar entidades)
    public PagedResult<TOut> Map<TOut>(Func<T, TOut> map) =>
        new(Total, Page, PageSize, Items.Select(map).ToList());
}

public static class PagingExtensions
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    // A consulta PRECISA estar ordenada antes de chamar. Sem ordem, o banco pode devolver
    // os itens em ordens diferentes a cada chamada e uma página repetiria itens da outra.
    // Valores fora do limite são corrigidos (page mínima 1, pageSize entre 1 e 100), nunca viram erro.
    public static async Task<PagedResult<T>> ToPagedAsync<T>(
        this IQueryable<T> query, int? page, int? pageSize, CancellationToken cancellationToken = default)
    {
        var size = Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize);
        var current = Math.Clamp(page ?? 1, 1, 1_000_000);   // o teto evita estouro na conta do Skip

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .Skip((current - 1) * size)
            .Take(size)
            .ToListAsync(cancellationToken);

        return new PagedResult<T>(total, current, size, items);
    }
}
