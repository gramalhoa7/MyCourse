using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MyCourse.Data;
using MyCourse.Models;

namespace MyCourse.Routes;

public static class VideosRoute
{
    public static void VideosRoutes(this WebApplication app)
    {
        // Uma aula: só quem tem plano que libera a matéria dela
        app.MapGet("Lessons/{id:guid}", async (DBContext context, Guid id, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var video = await context.Videos
                .Where(v => v.Id == id)
                .Select(v => new { v.Id, v.Title, v.Description, v.Order, v.Duration, v.Url, v.TopicId, Matter = v.Topic.Branch.Matter })
                .FirstOrDefaultAsync();
            if (video == null)
                return Results.NotFound();

            if (!await context.HasAccessAsync(user, userId.Value, video.Matter))
                return RouteHelpers.NoAccess();

            return Results.Ok(video);
        }).RequireAuthorization();

        // Catálogo da matéria: todo aluno vê os títulos, mas o link do vídeo só vem para quem tem plano
        app.MapGet("Lessons", async (DBContext context, Matters? mat, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            if (mat == null)
            {
                return Results.BadRequest("Matter parameter is required.");
            }

            var hasAccess = await context.HasAccessAsync(user, userId.Value, mat.Value);
            var videos = await context.Videos
                .Where(v => v.Topic.Branch.Matter == mat)
                .OrderBy(v => v.Order)
                .Select(v => new
                {
                    v.Id,
                    v.Title,
                    v.Description,
                    v.Order,
                    v.Duration,
                    v.TopicId,
                    Url = hasAccess ? v.Url : null,
                    Locked = !hasAccess
                })
                .ToListAsync();
            return Results.Ok(videos);
        }).RequireAuthorization();

        app.MapGet("Controlpanel/Lessons", async (DBContext context) =>
        {
            var videos = await context.Videos.ToListAsync();
            return Results.Ok(videos);
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff));

        app.MapPost("Controlpanel/Lessons", async (DBContext context, VideosRequest req, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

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

            var video = new Videos(req.Title, req.Description ?? string.Empty, order, req.Url, req.TopicId);

            context.Videos.Add(video);
            await context.SaveChangesAsync();
            return Results.Ok(video);
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff));

        app.MapPut("Controlpanel/Lessons/{id:guid}", async (DBContext context, Guid id, VideosRequest req) =>
        {
            var video = await context.Videos.FindAsync(id);
            if (video == null)
                return Results.NotFound();

            video.Title = req.Title;
            video.Description = req.Description ?? string.Empty;
            video.Url = req.Url;
            video.TopicId = req.TopicId;

            await context.SaveChangesAsync();
            return Results.Ok(video);
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff));

        app.MapDelete("Controlpanel/Lessons/{id:guid}", async (DBContext context, Guid id) =>
        {
            var video = await context.Videos.FindAsync(id);
            if (video == null)
                return Results.NotFound();

            context.Videos.Remove(video);
            await context.SaveChangesAsync();
            return Results.Ok();
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff));
    }
}
