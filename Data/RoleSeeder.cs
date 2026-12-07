using Microsoft.AspNetCore.Identity;
using MyCourse.Models;

namespace MyCourse.Data;

public static class RoleSeeder
{
    // Cria os papéis (Admin, Staff, Support e Student) e, se existir "Seed:AdminEmail" na configuração,
    // torna essa conta administradora (a conta precisa já estar cadastrada).
    public static async Task SeedAsync(IServiceProvider services, IConfiguration config)
    {
        using var scope = services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("RoleSeeder");

        try
        {
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Users>>();

            foreach (var role in Roles.All)
            {
                if (!await roleManager.RoleExistsAsync(role))
                    await roleManager.CreateAsync(new IdentityRole<Guid>(role));
            }

            var adminEmail = config["Seed:AdminEmail"];
            if (string.IsNullOrWhiteSpace(adminEmail)) return;

            var admin = await userManager.FindByEmailAsync(adminEmail);

            // Só em desenvolvimento: se existir "Seed:AdminPassword", cria a conta admin sozinha.
            // Assim dá para testar sem cadastrar e reiniciar a API na mão.
            var adminPassword = config["Seed:AdminPassword"];
            if (admin == null && !string.IsNullOrWhiteSpace(adminPassword))
            {
                admin = new Users { UserName = adminEmail, Email = adminEmail, Name = "Admin", EmailConfirmed = true };
                var created = await userManager.CreateAsync(admin, adminPassword);
                if (!created.Succeeded)
                {
                    logger.LogWarning("Não foi possível criar o admin: {Errors}",
                        string.Join("; ", created.Errors.Select(e => e.Description)));
                    return;
                }
            }

            if (admin == null)
            {
                logger.LogWarning("Seed:AdminEmail {Email} não está cadastrado ainda.", adminEmail);
                return;
            }

            if (!await userManager.IsInRoleAsync(admin, Roles.Admin))
                await userManager.AddToRoleAsync(admin, Roles.Admin);
        }
        catch (Exception ex)
        {
            // Acontece se o banco ainda não foi criado (antes do "database update")
            logger.LogWarning(ex, "Não foi possível criar os papéis agora.");
        }
    }
}
