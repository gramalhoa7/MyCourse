using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MyCourse.Data;
using MyCourse.Models;

namespace MyCourse.Routes;

public static class PlansRoute
{
    // Só um plano pode estar em destaque: desmarca todos os outros
    private static async Task ClearOtherHighlightsAsync(DBContext context, int exceptId)
    {
        var others = await context.Plans
            .Where(p => p.Highlight == true && p.Id != exceptId)
            .ToListAsync();

        foreach (var other in others)
            other.Highlight = false;
    }

    // Resposta do plano (com as matérias). Não devolvemos a entidade direto para não criar ciclo no JSON.
    private static object ToResponse(Plans p) => new
    {
        p.Id,
        p.Name,
        p.Description,
        p.Price,
        p.PlanTimeSpanId,
        p.Highlight,
        p.Order,
        p.Status,
        Matters = p.PlanMatters.Select(m => m.Matter).OrderBy(m => m).ToList()
    };

    // Matérias do pedido: pelo menos uma, todas válidas, sem repetir
    private static (List<Matters>? Matters, string? Error) ParseMatters(PlansRequest req)
    {
        var matters = (req.Matters ?? new()).Distinct().ToList();
        if (matters.Count == 0) return (null, "Choose at least one matter.");
        if (matters.Any(m => !Enum.IsDefined(m))) return (null, "Invalid matter.");
        return (matters, null);
    }

    // Nome, preço e prazo: devolve a mensagem de erro, ou null se estiver tudo certo
    private static async Task<string?> ValidateAsync(DBContext context, PlansRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) return "Name cannot be empty.";
        if (req.Name.Trim().Length > 100) return "Name must have at most 100 characters.";
        if (req.Price < 0) return "Price cannot be negative.";
        if (!await context.PlanTimeSpans.AnyAsync(t => t.Id == req.PlanTimeSpanId))
            return "Plan time span not found.";
        return null;
    }

    public static void PlansRoutes(this WebApplication app)
    {
        app.MapGet("Plans", async (DBContext context) =>
        {
            var plans = await context.Plans
                .Include(p => p.PlanMatters)
                .Where(i => i.Status == true)
                .OrderBy(o => o.Order)
                .ToListAsync();
            return Results.Ok(plans.Select(ToResponse));
        }).RequireRateLimiting("Per-User");

        app.MapGet("AllPlans", async (DBContext context) =>
        {
            var plans = await context.Plans.Include(p => p.PlanMatters).ToListAsync();
            return Results.Ok(plans.Select(ToResponse));
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff)).RequireRateLimiting("Per-User");

        // Criar plano. A ordem escolhida abre espaço: quem estava nela (ou depois) desce uma posição.
        app.MapPost("Plans", async (DBContext context, PlansRequest req, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var invalid = await ValidateAsync(context, req);
            if (invalid != null) return Results.BadRequest(invalid);

            var (matters, error) = ParseMatters(req);
            if (matters == null) return Results.BadRequest(error);

            var maxOrder = await context.Plans
                .Where(p => p.Status == true)
                .MaxAsync(p => (int?)p.Order) ?? 0;

            // Sem ordem: vai para o fim. Com ordem: fica entre 1 e fim+1, sem deixar buracos
            var order = Math.Clamp(req.Order ?? maxOrder + 1, 1, maxOrder + 1);

            var toShift = await context.Plans
                .Where(p => p.Status == true && p.Order >= order)
                .ToListAsync();

            foreach (var other in toShift)
                other.Order++;

            var plan = new Plans(req.Name.Trim(), req.Description?.Trim() ?? string.Empty, req.Price, req.PlanTimeSpanId, req.Highlight, order);

            foreach (var matter in matters)
                plan.PlanMatters.Add(new PlanMatters { Matter = matter });

            if (plan.Highlight == true)
                await ClearOtherHighlightsAsync(context, 0);

            context.Plans.Add(plan);
            await context.SaveChangesAsync();   // tudo numa transação só
            return Results.Ok(ToResponse(plan));
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff)).RequireRateLimiting("Per-User");

        // Editar plano. Se vier uma ordem nova, só os planos entre a posição antiga e a nova se movem.
        app.MapPut("Plans/{id:int}", async (DBContext context, int id, PlansRequest req, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var invalid = await ValidateAsync(context, req);
            if (invalid != null) return Results.BadRequest(invalid);

            var (matters, error) = ParseMatters(req);
            if (matters == null) return Results.BadRequest(error);

            var plan = await context.Plans.Include(p => p.PlanMatters).FirstOrDefaultAsync(o => o.Id == id);
            if (plan == null) return Results.NotFound();

            // Sem ordem no pedido: o plano continua onde está
            if (req.Order != null && plan.Status == true)
            {
                var maxOrder = await context.Plans
                    .Where(p => p.Status == true)
                    .MaxAsync(p => (int?)p.Order) ?? 0;

                var oldOrder = plan.Order;
                var newOrder = Math.Clamp(req.Order.Value, 1, maxOrder);

                if (newOrder < oldOrder)
                {
                    // Subiu na lista: quem estava no caminho desce uma posição
                    var inTheWay = await context.Plans
                        .Where(p => p.Status == true && p.Id != id && p.Order >= newOrder && p.Order < oldOrder)
                        .ToListAsync();

                    foreach (var other in inTheWay)
                        other.Order++;
                }
                else if (newOrder > oldOrder)
                {
                    // Desceu na lista: quem estava no caminho sobe uma posição
                    var inTheWay = await context.Plans
                        .Where(p => p.Status == true && p.Id != id && p.Order > oldOrder && p.Order <= newOrder)
                        .ToListAsync();

                    foreach (var other in inTheWay)
                        other.Order--;
                }

                plan.Order = newOrder;
            }

            if (req.Highlight == true)
                await ClearOtherHighlightsAsync(context, id);

            plan.Name = req.Name.Trim();
            plan.Description = req.Description?.Trim() ?? string.Empty;
            plan.Price = req.Price;
            plan.PlanTimeSpanId = req.PlanTimeSpanId;
            plan.Highlight = req.Highlight;

            // Matérias: remove as que saíram e acrescenta as novas
            var toRemove = plan.PlanMatters.Where(m => !matters.Contains(m.Matter)).ToList();
            context.PlanMatters.RemoveRange(toRemove);
            foreach (var matter in matters.Where(m => plan.PlanMatters.All(x => x.Matter != m)))
                plan.PlanMatters.Add(new PlanMatters { Matter = matter });

            await context.SaveChangesAsync();
            return Results.Ok(ToResponse(plan));
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff)).RequireRateLimiting("Per-User");

        // "Apagar" plano: desativa (Status = false) e fecha o buraco na ordem.
        // Não apaga de verdade porque contratos antigos ainda apontam para ele.
        app.MapDelete("Plans/{id:int}", async (DBContext context, int id, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var plan = await context.Plans.FirstOrDefaultAsync(o => o.Id == id);
            if (plan == null) return Results.NotFound();

            if (plan.Status == true)
            {
                var deletedOrder = plan.Order;

                var after = await context.Plans
                    .Where(p => p.Status == true && p.Id != id && p.Order > deletedOrder)
                    .ToListAsync();

                foreach (var other in after)
                    other.Order--;
            }

            plan.Status = false;
            plan.Highlight = false;

            await context.SaveChangesAsync();
            return Results.Ok();
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff)).RequireRateLimiting("Per-User");
    }
}