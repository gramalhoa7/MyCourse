using MyCourse.Services;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MyCourse.Data;
using MyCourse.Models;

namespace MyCourse.Routes;

public static class VideosRoute
{
    // Título, link e tópico: devolve a mensagem de erro, ou null se estiver tudo certo
    private static async Task<string?> ValidateAsync(DBContext context, VideosRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Title)) return "Title cannot be empty.";
        if (string.IsNullOrWhiteSpace(req.Url)) return "Url cannot be empty.";
        if (!await context.Topics.AnyAsync(t => t.Id == req.TopicId)) return "Topic not found.";
        return null;
    }

    public static void VideosRoutes(this WebApplication app)
    {
        // Uma aula: só quem tem plano que libera a matéria dela
        app.MapGet("Lessons/{id:guid}", async (DBContext context, Guid id, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var video = await context.Videos
                .Where(v => v.Id == id)
                .Select(v => new { v.Id, v.Title, v.Description, v.Order, v.Duration, v.Url, v.TopicId, TopicName = v.Topic.Name, BranchId = v.Topic.BranchId, BranchName = v.Topic.Branch.Name, Matter = v.Topic.Branch.Matter })
                .FirstOrDefaultAsync();
            if (video == null)
                return Results.NotFound();

            if (!await context.HasAccessAsync(user, userId.Value, video.Matter))
                return RouteHelpers.NoAccess();

            return Results.Ok(video);
        }).RequireAuthorization().RequireRateLimiting("Per-User");

        // Catálogo da matéria: todo aluno vê os títulos, mas o link do vídeo só vem para quem tem plano
        app.MapGet("Lessons", async (DBContext context, Matters? mat, int? branchId, int? topicId, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            if (mat == null)
            {
                return Results.BadRequest("Matter parameter is required.");
            }

            var hasAccess = await context.HasAccessAsync(user, userId.Value, mat.Value);
            // branchId (área) e topicId (tópico) são filtros opcionais
            var query = context.Videos.Where(v => v.Topic.Branch.Matter == mat);
            if (branchId != null) query = query.Where(v => v.Topic.BranchId == branchId);
            if (topicId != null) query = query.Where(v => v.TopicId == topicId);

            var videos = await query
                .OrderBy(v => v.Order)
                .Select(v => new
                {
                    v.Id,
                    v.Title,
                    v.Description,
                    v.Order,
                    v.Duration,
                    v.TopicId,
                    TopicName = v.Topic.Name,
                    BranchId = v.Topic.BranchId,
                    BranchName = v.Topic.Branch.Name,
                    Url = hasAccess ? v.Url : null,
                    Locked = !hasAccess
                })
                .ToListAsync();
            return Results.Ok(videos);
        }).RequireAuthorization().RequireRateLimiting("Per-User");

        // Painel da equipe, paginado. Filtros opcionais: matter, topicId e search (parte do título)
        app.MapGet("Controlpanel/Lessons", async (DBContext context, Matters? matter, int? topicId, string? search, int? page, int? pageSize) =>
        {
            var query = context.Videos.AsQueryable();
            if (matter != null) query = query.Where(v => v.Topic.Branch.Matter == matter);
            if (topicId != null) query = query.Where(v => v.TopicId == topicId);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var text = search.Trim();
                query = query.Where(v => v.Title.Contains(text));
            }

            var videos = await query
                .OrderBy(v => v.Order).ThenBy(v => v.Id)
                .Select(v => new
                {
                    v.Id, v.Title, v.Description, v.Order, v.Duration, v.Url, v.TopicId,
                    TopicName = v.Topic.Name,
                    BranchId = v.Topic.BranchId,
                    BranchName = v.Topic.Branch.Name,
                    Matter = v.Topic.Branch.Matter
                })
                .ToPagedAsync(page, pageSize);
            return Results.Ok(videos);
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff)).RequireRateLimiting("Per-User");

        app.MapPost("Controlpanel/Lessons", async (DBContext context, VideosRequest req, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var invalid = await ValidateAsync(context, req);
            if (invalid != null) return Results.BadRequest(invalid);

            var maxOrder = await context.Videos
                .MaxAsync(p => (int?)p.Order) ?? 0;

            // Sem ordem (0): vai para o fim. Com ordem: fica entre 1 e fim+1, sem deixar buracos
            var order = req.Order == 0
                ? maxOrder + 1
                : Math.Clamp(req.Order, 1, maxOrder + 1);

            var toShift = await context.Videos
                .Where(v => v.Order >= order)
                .ToListAsync();

            foreach (var other in toShift)
                other.Order++;

            var video = new Videos(req.Title.Trim(), req.Description ?? string.Empty, order, req.Url.Trim(), req.TopicId);

            context.Videos.Add(video);
            await context.SaveChangesAsync();
            return Results.Ok(video);
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff)).RequireRateLimiting("Per-User");

        app.MapPut("Controlpanel/Lessons/{id:guid}", async (DBContext context, Guid id, VideosRequest req) =>
        {
            var video = await context.Videos.FindAsync(id);
            if (video == null)
                return Results.NotFound();

            var invalid = await ValidateAsync(context, req);
            if (invalid != null) return Results.BadRequest(invalid);

            video.Title = req.Title.Trim();
            video.Description = req.Description ?? string.Empty;
            video.Url = req.Url.Trim();
            video.TopicId = req.TopicId;

            await context.SaveChangesAsync();
            return Results.Ok(video);
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff)).RequireRateLimiting("Per-User");

        app.MapDelete("Controlpanel/Lessons/{id:guid}", async (DBContext context, Guid id) =>
        {
            var video = await context.Videos.FindAsync(id);
            if (video == null)
                return Results.NotFound();

            context.Videos.Remove(video);
            await context.SaveChangesAsync();
            return Results.Ok();
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff)).RequireRateLimiting("Per-User");
    }
}
