using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MyCourse.Data;
using MyCourse.Models;

namespace MyCourse.Routes;

public static class SubjectsRoute
{
    public static void SubjectsRoutes(this WebApplication app)
    {
        app.MapPost("Subjects", async (DBContext context, UserManager<Users> userManager, ClaimsPrincipal user, SubjectsRequest req) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            if (string.IsNullOrWhiteSpace(req.Subject))
                return Results.BadRequest("Subject cannot be empty.");

            var subject = new Subjects(req.Subject.Trim());
            context.Subjects.Add(subject);
            await context.SaveChangesAsync();

            return Results.Created($"Subjects/{subject.Id}", subject);
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff, Roles.Support)).RequireRateLimiting("Per-User");

        app.MapGet("Subjects", async (DBContext context) =>
        {
            var subs = await context.Subjects.ToListAsync();
            if (subs == null) return Results.NotFound();

            return Results.Ok(subs);
        }).RequireRateLimiting("Per-User");

        app.MapDelete("Subjects/{Id:int}", async (DBContext context, UserManager<Users> userManager, ClaimsPrincipal user, int id) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();   

            var sub = await context.Subjects.FindAsync(id);
            if (sub == null) return Results.NotFound();

            context.Subjects.Remove(sub);
            await context.SaveChangesAsync();
            return Results.Ok();
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff, Roles.Support)).RequireRateLimiting("Per-User");
    }
}