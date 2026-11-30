using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MyCourse.Data;
using System.Security.Claims;
using MyCourse.Models;

namespace MyCourse.Routes;

public static class RouteHelpers
{
    // Id de quem está logado, lido do token. Nunca confie num UserId enviado pelo front.
    public static Guid? GetCurrentUserId(this UserManager<Users> userManager, ClaimsPrincipal user)
    {
        var text = userManager.GetUserId(user);
        return Guid.TryParse(text, out var id) ? id : null;
    }

    // Administrador ou funcionário
    public static bool IsStaff(this ClaimsPrincipal user) =>
        user.IsInRole(Roles.Admin) || user.IsInRole(Roles.Staff);

    // Equipe que pode atender chamados: Admin, Staff ou Support
    public static bool IsSupportTeam(this ClaimsPrincipal user) =>
        user.IsStaff() || user.IsInRole(Roles.Support);

    // O aluno tem contrato ativo (e dentro do prazo) cujo plano libera esta matéria?
    // Admin e Staff sempre têm acesso.
    public static async Task<bool> HasAccessAsync(this DBContext context, ClaimsPrincipal user, Guid userId, Matters matter)
    {
        if (user.IsStaff()) return true;

        var now = DateTime.UtcNow;
        return await context.Contracts.AnyAsync(c =>
            c.UserId == userId
            && c.Status == ContractStatus.Active
            && (c.EndDate == null || c.EndDate > now)
            && c.Plan.PlanMatters.Any(m => m.Matter == matter));
    }

    // Resposta padrão quando falta plano: 403 com uma mensagem clara
    public static IResult NoAccess() =>
        Results.Json(new { error = "You need an active plan that includes this matter." },
            statusCode: StatusCodes.Status403Forbidden);
}
