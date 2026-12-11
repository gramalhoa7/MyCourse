using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MyCourse.Data;
using MyCourse.Models;
using MyCourse.Services;

namespace MyCourse.Routes;

public static class ProfilesRoute
{
    private const long MaxPhotoBytes = 2 * 1024 * 1024;   // 2 MB
    private static readonly Regex PhoneRegex = new(@"^[0-9+()\-\s]{8,20}$");

    // ---------- Respostas ----------
    // Nunca devolvemos a entidade Users direto: ela tem hash da senha, security stamp etc.

    private static int? AgeFrom(DateTime? birth)
    {
        if (birth == null) return null;
        var today = DateTime.UtcNow.Date;
        var age = today.Year - birth.Value.Year;
        if (birth.Value.Date > today.AddYears(-age)) age--;   // ainda não fez aniversário este ano
        return age;
    }

    private static string? Photo(Users u) => string.IsNullOrEmpty(u.ProfilePhoto) ? null : u.ProfilePhoto;

    // Perfil completo: para o dono e para a equipe
    private static object ToResponse(Users u) => new
    {
        u.Id,
        u.Email,
        u.Name,
        u.PhoneNumber,
        ProfilePhoto = Photo(u),
        u.BirthDate,
        Age = AgeFrom(u.BirthDate),
        u.EducationalLevel,
        u.Objective,
        u.City,
        u.State,
        u.Status
    };

    // Perfil público: o que qualquer aluno logado pode ver de outra pessoa
    private static object ToPublic(Users u) => new { u.Id, u.Name, ProfilePhoto = Photo(u) };

    // ---------- Validação ----------
    // requireAll = true (PUT): campos obrigatórios precisam vir. false (PATCH): valida só o que veio.
    private static string? Validate(UsersRequest req, bool requireAll)
    {
        if (requireAll || req.Name != null)
        {
            if (string.IsNullOrWhiteSpace(req.Name)) return "Name cannot be empty.";
            if (req.Name.Trim().Length > 150) return "Name must have at most 150 characters.";
        }

        if (requireAll || req.BirthDate != null)
        {
            if (req.BirthDate == null) return "Birth date is required.";
            var birth = req.BirthDate.Value.Date;
            if (birth > DateTime.UtcNow.Date) return "Birth date cannot be in the future.";
            if (birth < new DateTime(1900, 1, 1)) return "Birth date is too old.";
        }

        if (req.EducationalLevel != null && !Enum.IsDefined(req.EducationalLevel.Value))
            return "Invalid educational level.";

        if (req.Objective != null && !Enum.IsDefined(req.Objective.Value))
            return "Invalid objective.";

        if (requireAll || req.City != null)
        {
            if (string.IsNullOrWhiteSpace(req.City)) return "City cannot be empty.";
            if (req.City.Trim().Length > 100) return "City must have at most 100 characters.";
        }

        if (requireAll || req.State != null)
        {
            if (string.IsNullOrWhiteSpace(req.State)) return "State cannot be empty.";
            if (req.State.Trim().Length > 50) return "State must have at most 50 characters.";
        }

        if (!string.IsNullOrWhiteSpace(req.PhoneNumber) && !PhoneRegex.IsMatch(req.PhoneNumber.Trim()))
            return "Invalid phone number.";

        return null;
    }

    // PUT substitui tudo (opcionais ausentes viram vazio). PATCH muda só o que veio.
    private static void Apply(Users u, UsersRequest req, bool replace)
    {
        if (replace || req.Name != null) u.Name = req.Name!.Trim();
        if (replace || req.BirthDate != null) u.BirthDate = req.BirthDate!.Value.Date;
        if (replace || req.City != null) u.City = req.City!.Trim();
        if (replace || req.State != null) u.State = req.State!.Trim();

        if (replace || req.EducationalLevel != null) u.EducationalLevel = req.EducationalLevel;
        if (replace || req.Objective != null) u.Objective = req.Objective;
        if (replace || req.PhoneNumber != null)
            u.PhoneNumber = string.IsNullOrWhiteSpace(req.PhoneNumber) ? null : req.PhoneNumber.Trim();
    }

    // ---------- Foto ----------
    // Descobre o tipo pelos primeiros bytes do arquivo (a "assinatura"), não pelo nome nem pelo
    // Content-Type, que o cliente pode mentir. Só aceita JPEG, PNG e WebP.
    private static string? DetectImageExtension(byte[] h, int length)
    {
        if (length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return ".jpg";

        if (length >= 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47
                        && h[4] == 0x0D && h[5] == 0x0A && h[6] == 0x1A && h[7] == 0x0A) return ".png";

        if (length >= 12 && h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F'
                         && h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P') return ".webp";

        return null;
    }

    // ---------- Ativar / desativar conta ----------
    // Desativar = Status "Inactive" + bloqueio de login (lockout) do Identity.
    // Os tokens que já existem: o access token é barrado pelo ActiveUserMiddleware (a cada
    // requisição) e o refresh token morre porque trocamos o security stamp.
    private static async Task SetActiveAsync(UserManager<Users> userManager, Users target, bool active)
    {
        target.Status = active ? "Active" : "Inactive";
        await userManager.UpdateAsync(target);
        await userManager.SetLockoutEnabledAsync(target, true);
        await userManager.SetLockoutEndDateAsync(target, active ? null : DateTimeOffset.MaxValue);
        if (!active)
            await userManager.UpdateSecurityStampAsync(target);
    }

    public static void ProfilesRoutes(this WebApplication app)
    {
        // Meu perfil
        app.MapGet("Profile", async (UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var me = await userManager.FindByIdAsync(userId.Value.ToString());
            if (me == null) return Results.NotFound();

            return Results.Ok(ToResponse(me));
        }).RequireAuthorization().RequireRateLimiting("Per-User");

        // Diagnóstico: papéis no banco x papéis dentro do token. Se forem diferentes, faça login de novo.
        app.MapGet("Profile/Roles", async (UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var me = await userManager.FindByIdAsync(userId.Value.ToString());
            if (me == null) return Results.NotFound();

            return Results.Ok(new
            {
                InDatabase = await userManager.GetRolesAsync(me),
                InToken = user.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList()
            });
        }).RequireAuthorization().RequireRateLimiting("Per-User");

        // Perfil de outra pessoa: público (nome e foto) para alunos; completo para a equipe e para o dono
        app.MapGet("Profile/{id:guid}", async (Guid id, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var target = await userManager.FindByIdAsync(id.ToString());
            if (target == null) return Results.NotFound();

            if (id == userId || user.IsSupportTeam())
                return Results.Ok(ToResponse(target));

            if (target.Status == "Inactive") return Results.NotFound();
            return Results.Ok(ToPublic(target));
        }).RequireAuthorization().RequireRateLimiting("Per-User");

        // Equipe: lista de pessoas, com busca por nome ou e-mail e páginas
        app.MapGet("Profiles", async (DBContext context, string? search, int? page, int? pageSize) =>
        {
            var query = context.Users.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(u => u.Name.Contains(term) || (u.Email != null && u.Email.Contains(term)));
            }

            var size = Math.Clamp(pageSize ?? 20, 1, 100);
            var current = Math.Max(page ?? 1, 1);

            var total = await query.CountAsync();
            var items = await query
                .OrderBy(u => u.Name)
                .Skip((current - 1) * size)
                .Take(size)
                .Select(u => new { u.Id, u.Email, u.Name, u.ProfilePhoto, u.City, u.State, u.Objective, u.Status })
                .ToListAsync();

            return Results.Ok(new { total, page = current, pageSize = size, items });
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff, Roles.Support)).RequireRateLimiting("Per-User");

        // Substitui os dados do meu perfil (nome, nascimento, cidade e estado são obrigatórios)
        app.MapPut("Profile", async (UsersRequest req, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var error = Validate(req, requireAll: true);
            if (error != null) return Results.BadRequest(error);

            var me = await userManager.FindByIdAsync(userId.Value.ToString());
            if (me == null) return Results.NotFound();

            Apply(me, req, replace: true);
            await userManager.UpdateAsync(me);
            return Results.Ok(ToResponse(me));
        }).RequireAuthorization().RequireRateLimiting("Per-User");

        // Muda só os campos enviados (para limpar um campo opcional, use o PUT)
        app.MapPatch("Profile", async (UsersRequest req, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var error = Validate(req, requireAll: false);
            if (error != null) return Results.BadRequest(error);

            var me = await userManager.FindByIdAsync(userId.Value.ToString());
            if (me == null) return Results.NotFound();

            Apply(me, req, replace: false);
            await userManager.UpdateAsync(me);
            return Results.Ok(ToResponse(me));
        }).RequireAuthorization().RequireRateLimiting("Per-User");

        // ---------- Foto de perfil ----------
        // Envio em multipart/form-data, campo "file". Troca a foto anterior.
        app.MapPost("Profile/Photo", async (IFormFile file, IPhotoStorage storage,
            UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            if (file == null || file.Length == 0)
                return Results.BadRequest("Send an image in the \"file\" field.");
            if (file.Length > MaxPhotoBytes)
                return Results.Problem("The image must be at most 2 MB.", statusCode: StatusCodes.Status413PayloadTooLarge);

            // 1) Lê só o começo do arquivo para descobrir o tipo real
            var header = new byte[12];
            int read;
            await using (var probe = file.OpenReadStream())
                read = await probe.ReadAsync(header);

            var extension = DetectImageExtension(header, read);
            if (extension == null)
                return Results.BadRequest("Only JPEG, PNG or WebP images are accepted.");

            var me = await userManager.FindByIdAsync(userId.Value.ToString());
            if (me == null) return Results.NotFound();

            // 2) Salva o arquivo novo e guarda o endereço no perfil
            string url;
            await using (var stream = file.OpenReadStream())
                url = await storage.SaveProfilePhotoAsync(userId.Value, stream, extension);

            var oldUrl = me.ProfilePhoto;
            me.ProfilePhoto = url;
            await userManager.UpdateAsync(me);

            // 3) Só depois de tudo certo, apaga a foto antiga
            storage.Delete(oldUrl);

            return Results.Ok(new { ProfilePhoto = url });
        }).RequireAuthorization().DisableAntiforgery().RequireRateLimiting("Per-User");

        // Remove a minha foto
        app.MapDelete("Profile/Photo", async (IPhotoStorage storage, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var me = await userManager.FindByIdAsync(userId.Value.ToString());
            if (me == null) return Results.NotFound();

            var oldUrl = me.ProfilePhoto;
            me.ProfilePhoto = string.Empty;
            await userManager.UpdateAsync(me);
            storage.Delete(oldUrl);

            return Results.NoContent();
        }).RequireAuthorization().RequireRateLimiting("Per-User");

        // ---------- Conta ----------
        // Desativar a minha própria conta (a equipe pode reativar)
        app.MapDelete("Profile", async (UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var me = await userManager.FindByIdAsync(userId.Value.ToString());
            if (me == null) return Results.NotFound();

            await SetActiveAsync(userManager, me, active: false);
            return Results.NoContent();
        }).RequireAuthorization().RequireRateLimiting("Per-User");

        // Equipe: desativa a conta de outra pessoa (só um Admin mexe em conta de Admin)
        app.MapDelete("Profile/{id:guid}", async (Guid id, UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var target = await userManager.FindByIdAsync(id.ToString());
            if (target == null) return Results.NotFound();

            if (await userManager.IsInRoleAsync(target, Roles.Admin) && !user.IsInRole(Roles.Admin))
                return Results.Forbid();

            await SetActiveAsync(userManager, target, active: false);
            return Results.NoContent();
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff)).RequireRateLimiting("Per-User");

        // ---------- Papéis (só Admin) ----------
        // Papéis que o Admin pode dar ou tirar. "Student" é o papel padrão do aluno e não é gerenciado aqui.
        // Devolve o nome certo (Admin, Staff ou Support), aceitando maiúsculas/minúsculas, ou null se não existir.
        static string? ManageableRole(string role) =>
            new[] { Roles.Admin, Roles.Staff, Roles.Support }
                .FirstOrDefault(r => string.Equals(r, role, StringComparison.OrdinalIgnoreCase));

        // Ver os papéis de uma conta
        app.MapGet("Profile/{id:guid}/Roles", async (Guid id, UserManager<Users> userManager) =>
        {
            var target = await userManager.FindByIdAsync(id.ToString());
            if (target == null) return Results.NotFound();

            return Results.Ok(new { userId = id, roles = await userManager.GetRolesAsync(target) });
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin)).RequireRateLimiting("Per-User");

        // Dar um papel a uma conta (se ela já tem, nada muda)
        app.MapPut("Profile/{id:guid}/Roles/{role}", async (Guid id, string role, UserManager<Users> userManager) =>
        {
            var name = ManageableRole(role);
            if (name == null)
                return Results.BadRequest($"Role must be one of: {Roles.Admin}, {Roles.Staff}, {Roles.Support}.");

            var target = await userManager.FindByIdAsync(id.ToString());
            if (target == null) return Results.NotFound();

            if (!await userManager.IsInRoleAsync(target, name))
            {
                var result = await userManager.AddToRoleAsync(target, name);
                if (!result.Succeeded)
                    return Results.BadRequest(string.Join("; ", result.Errors.Select(e => e.Description)));

                // Os papéis ficam dentro do token: trocar o stamp derruba o refresh token e a pessoa entra de novo já com o papel certo
                await userManager.UpdateSecurityStampAsync(target);
            }

            return Results.Ok(new { userId = id, roles = await userManager.GetRolesAsync(target) });
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin)).RequireRateLimiting("Per-User");

        // Tirar um papel de uma conta (se ela não tem, nada muda). Nunca deixa o sistema sem nenhum Admin ativo.
        app.MapDelete("Profile/{id:guid}/Roles/{role}", async (Guid id, string role, UserManager<Users> userManager) =>
        {
            var name = ManageableRole(role);
            if (name == null)
                return Results.BadRequest($"Role must be one of: {Roles.Admin}, {Roles.Staff}, {Roles.Support}.");

            var target = await userManager.FindByIdAsync(id.ToString());
            if (target == null) return Results.NotFound();

            if (await userManager.IsInRoleAsync(target, name))
            {
                if (name == Roles.Admin)
                {
                    var activeAdmins = (await userManager.GetUsersInRoleAsync(Roles.Admin))
                        .Count(u => u.Status == "Active");
                    if (activeAdmins <= 1)
                        return Results.Conflict("There must be at least one active Admin.");
                }

                var result = await userManager.RemoveFromRoleAsync(target, name);
                if (!result.Succeeded)
                    return Results.BadRequest(string.Join("; ", result.Errors.Select(e => e.Description)));

                await userManager.UpdateSecurityStampAsync(target);
            }

            return Results.Ok(new { userId = id, roles = await userManager.GetRolesAsync(target) });
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin)).RequireRateLimiting("Per-User");

        // Equipe: reativa uma conta
        app.MapPost("Profile/{id:guid}/Reactivate", async (Guid id, UserManager<Users> userManager) =>
        {
            var target = await userManager.FindByIdAsync(id.ToString());
            if (target == null) return Results.NotFound();

            await SetActiveAsync(userManager, target, active: true);
            return Results.NoContent();
        }).RequireAuthorization(o => o.RequireRole(Roles.Admin, Roles.Staff)).RequireRateLimiting("Per-User");
    }
}
