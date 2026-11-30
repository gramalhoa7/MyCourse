using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MyCourse.Data;
using MyCourse.Models;

namespace MyCourse.Routes;

public static class ProfilesRoute
{
    public static void ProfilesRoutes(this WebApplication app)
    {
        app.MapGet("Profile", async (DBContext context, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var profile = await context.Users.Where(o => o.Id == userId).FirstOrDefaultAsync();
            return Results.Ok(profile);
        });

        app.MapPatch("Profile", async (DBContext context, UsersRequest req, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            if (req.Age is < 0)
            {
                return Results.BadRequest("Age cannot be negative.");
            }

            if (req.EducationalLevel != null && !Enum.IsDefined(req.EducationalLevel.Value))
            {
                return Results.BadRequest("Invalid educational level.");
            }

            var profile = await context.Users.FirstOrDefaultAsync(u => u.Id == userId.Value);
            if (profile == null) return Results.NotFound();

            if (req.ProfilePhoto != null) profile.ProfilePhoto = req.ProfilePhoto;
            if (req.Name != null) profile.Name = req.Name;
            if (req.Age != null) profile.Age = req.Age;
            if (req.EducationalLevel != null) profile.EducationalLevel = req.EducationalLevel;
            if (req.BirthDate != null) profile.BirthDate = req.BirthDate;
            if (req.City != null) profile.City = req.City;
            if (req.State != null) profile.State = req.State;

            await context.SaveChangesAsync();
            return Results.Ok(profile);
        });
    }
}