using MyCourse.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using MyCourse.Data;
using MyCourse.Models;

namespace MyCourse.Routes;

public static class ContractsRoute
{
    // Formato da resposta (nunca devolvemos a entidade direto: ela aponta para usuário, plano etc.)
    private static object ToResponse(Contracts c, DateTime now) => new
    {
        c.Id,
        c.PlanId,
        PlanName = c.Plan.Name,
        Status = c.Status.ToString(),
        IsCurrent = c.IsCurrent(now),
        c.PricePaid,
        c.CreatedAt,
        c.PaidAt,
        c.StartDate,
        c.EndDate,                                   // null = vitalício (ou ainda não pago)
        Matters = c.Plan.PlanMatters.Select(m => m.Matter).OrderBy(m => m).ToList()
    };

    // Confirma o pagamento: libera o acesso e marca a pessoa como aluna (papel Student).
    // Usada pela confirmação manual da equipe e pelo plano gratuito. Mais tarde, o aviso
    // automático do gateway de pagamento (webhook) deve chamar a mesma lógica.
    private static async Task ActivateAsync(DBContext context, UserManager<Users> userManager, Contracts contract)
    {
        contract.Activate(contract.Plan.PlanTimeSpan);
        await context.SaveChangesAsync();

        var student = await userManager.FindByIdAsync(contract.UserId.ToString());
        if (student != null && !await userManager.IsInRoleAsync(student, Roles.Student))
            await userManager.AddToRoleAsync(student, Roles.Student);
    }

    public static void ContractsRoutes(this WebApplication app)
    {
        // Contratar um plano. Cria um contrato PENDENTE; o acesso só começa quando o pagamento é confirmado.
        app.MapPost("Contracts", async (DBContext context, ContractsRequest req, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var plan = await context.Plans
                .Include(p => p.PlanTimeSpan)
                .Include(p => p.PlanMatters)
                .FirstOrDefaultAsync(p => p.Id == req.PlanId && p.Status == true);
            if (plan == null) return Results.NotFound("Plan not found.");

            // Evita comprar duas vezes o mesmo plano (pendente ou ainda valendo)
            var now = DateTime.UtcNow;
            var alreadyHas = await context.Contracts.AnyAsync(c =>
                c.UserId == userId && c.PlanId == plan.Id
                && (c.Status == ContractStatus.Pending
                    || (c.Status == ContractStatus.Active && (c.EndDate == null || c.EndDate > now))));
            if (alreadyHas)
                return Results.Conflict("You already have a pending or active contract for this plan.");

            var contract = new Contracts(userId.Value, plan) { Plan = plan };
            context.Contracts.Add(contract);

            if (plan.Price == 0)
                await ActivateAsync(context, userManager, contract);   // plano gratuito: libera na hora
            else
                await context.SaveChangesAsync();

            return Results.Ok(ToResponse(contract, DateTime.UtcNow));
        }).RequireAuthorization().RequireRateLimiting("Per-User");

        // Meus contratos (do mais recente para o mais antigo)
        app.MapGet("Contracts/Mine", async (DBContext context, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var contracts = await context.Contracts
                .AsNoTracking()
                .Include(c => c.Plan).ThenInclude(p => p.PlanMatters)
                .Where(c => c.UserId == userId)
                .OrderByDescending(c => c.CreatedAt)
                .ToListAsync();

            var now = DateTime.UtcNow;
            return Results.Ok(contracts.Select(c => ToResponse(c, now)));
        }).RequireAuthorization().RequireRateLimiting("Per-User");

        // Resumo do acesso de quem está logado: o front usa para destravar ou trancar telas
        app.MapGet("Contracts/Access", async (DBContext context, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            if (user.IsStaff())
                return Results.Ok(new { HasAccess = true, Lifetime = true, ExpiresAt = (DateTime?)null,
                                        Matters = Enum.GetValues<Matters>().ToList() });

            var now = DateTime.UtcNow;
            var current = await context.Contracts
                .AsNoTracking()
                .Include(c => c.Plan).ThenInclude(p => p.PlanMatters)
                .Where(c => c.UserId == userId && c.Status == ContractStatus.Active
                            && (c.EndDate == null || c.EndDate > now))
                .ToListAsync();

            var matters = current
                .SelectMany(c => c.Plan.PlanMatters.Select(m => m.Matter))
                .Distinct()
                .OrderBy(m => m)
                .ToList();

            var lifetime = current.Any(c => c.EndDate == null);

            return Results.Ok(new
            {
                HasAccess = current.Count > 0,
                Lifetime = lifetime,
                ExpiresAt = lifetime ? null : current.Max(c => c.EndDate),   // fim do contrato mais longo
                Matters = matters
            });
        }).RequireAuthorization().RequireRateLimiting("Per-User");

        // Equipe: lista contratos (filtro opcional por status), do mais recente para o mais antigo
        app.MapGet("Contracts", async (DBContext context, ContractStatus? status, int? page, int? pageSize) =>
        {
            var query = context.Contracts.AsNoTracking().AsQueryable();
            if (status != null) query = query.Where(c => c.Status == status);

            var contracts = await query
                .Include(c => c.Plan).ThenInclude(p => p.PlanMatters)
                .Include(c => c.User)
                .OrderByDescending(c => c.CreatedAt).ThenBy(c => c.Id)
                .ToPagedAsync(page, pageSize);

            var now = DateTime.UtcNow;
            return Results.Ok(contracts.Map(c => new
            {
                Contract = ToResponse(c, now),
                UserId = c.UserId,
                UserEmail = c.User.Email
            }));
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff)).RequireRateLimiting("Per-User");

        // Equipe: confirma o pagamento de um contrato pendente
        app.MapPost("Contracts/{id:guid}/Confirm", async (DBContext context, Guid id, UserManager<Users> userManager) =>
        {
            var contract = await context.Contracts
                .Include(c => c.Plan).ThenInclude(p => p.PlanTimeSpan)
                .Include(c => c.Plan).ThenInclude(p => p.PlanMatters)
                .FirstOrDefaultAsync(c => c.Id == id);
            if (contract == null) return Results.NotFound();

            if (contract.Status != ContractStatus.Pending)
                return Results.Conflict("Only pending contracts can be confirmed.");

            await ActivateAsync(context, userManager, contract);
            return Results.Ok(ToResponse(contract, DateTime.UtcNow));
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff)).RequireRateLimiting("Per-User");

        // Cancelar: o dono cancela o que ainda está pendente; a equipe cancela qualquer um
        app.MapPost("Contracts/{id:guid}/Cancel", async (DBContext context, Guid id, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var contract = await context.Contracts
                .Include(c => c.Plan).ThenInclude(p => p.PlanMatters)
                .FirstOrDefaultAsync(c => c.Id == id);
            if (contract == null) return Results.NotFound();

            var isStaff = user.IsStaff();
            if (!isStaff && contract.UserId != userId) return Results.NotFound();   // não revela contrato alheio
            if (!isStaff && contract.Status != ContractStatus.Pending)
                return Results.BadRequest("Only pending contracts can be cancelled by the student. Contact support.");
            if (contract.Status == ContractStatus.Cancelled)
                return Results.Conflict("Contract is already cancelled.");

            contract.Status = ContractStatus.Cancelled;
            await context.SaveChangesAsync();
            return Results.Ok(ToResponse(contract, DateTime.UtcNow));
        }).RequireAuthorization().RequireRateLimiting("Per-User");
    }
}
