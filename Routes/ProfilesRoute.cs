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
        app.MapGet("Profiles", async (DBContext context, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();
            if (!user.IsStaff()) return Results.Forbid();

            var profile = await context.Users.Where(o => o.Id == userId).FirstOrDefaultAsync();
            return Results.Ok(profile);
        }).RequireAuthorization(Roles.Staff, Roles.Admin, Roles.Support);

        app.MapGet("Profile/{id:guid}", async (DBContext context, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var profile = await context.Users.Where(o => o.Id == userId).FirstOrDefaultAsync();
            return Results.Ok(profile);
        });

        app.MapPut("Profile", async (DBContext context, UsersRequest req) =>
        {
            if (req.Age is < 0)
            {
                return Results.BadRequest("Age cannot be negative.");
            }

            if (req.EducationalLevel != null && !Enum.IsDefined(req.EducationalLevel.Value))
            {
                return Results.BadRequest("Invalid educational level.");
            }

            if (req.Name == null || req.Name.Trim() == "")
            {
                return Results.BadRequest("Name cannot be empty.");
            }

            if (req.BirthDate == null || req.BirthDate > DateTime.Now)
            {
                return Results.BadRequest("Birth date cannot be in the future.");
            }

            if (req.State == null || req.State.Trim() == "")
            {
                return Results.BadRequest("State cannot be empty.");
            }

            if (req.City == null || req.City.Trim() == "")
            {
                return Results.BadRequest("City cannot be empty.");
            }

            var profile = new Users
            {
                Id = Guid.NewGuid(),
                ProfilePhoto = req.ProfilePhoto ?? string.Empty,
                Name = req.Name,
                Age = req.Age,
                EducationalLevel = req.EducationalLevel,
                BirthDate = req.BirthDate,
                City = req.City,
                State = req.State,
                Status = "Active"
            };

            await context.Users.AddAsync(profile);
            await context.SaveChangesAsync();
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

        app.MapDelete("Profile", async (DBContext context, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var profile = await context.Users.FirstOrDefaultAsync(u => u.Id == userId.Value);
            if (profile == null) return Results.NotFound();

            profile.Status = "Inactive";
            return Results.Ok();
        }).RequireAuthorization(Roles.Admin, Roles.Staff, Roles.Support);
    }
}