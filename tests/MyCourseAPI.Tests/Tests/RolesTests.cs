namespace MyCourseAPI.Tests.Tests;

// Dar e tirar papéis (Admin, Staff, Support) — só o Admin faz isso
[Collection(ApiCollection.Name)]
public class RolesTests
{
    private readonly ApiFactory _api;
    public RolesTests(ApiFactory api) => _api = api;

    private static string RolesUrl(Guid id, string? role = null) =>
        role == null ? $"/Profile/{id}/Roles" : $"/Profile/{id}/Roles/{role}";

    // ---------- Dar papel ----------

    [Fact]
    public async Task Admin_can_grant_a_role_and_it_shows_in_the_list()
    {
        var admin = await _api.AdminAsync();
        var student = await _api.NewStudentAsync();

        var result = await admin.PutAsync(RolesUrl(student.Id, "Staff"), null).ExpectJson();

        Assert.Contains("Staff", result.GetProperty("roles").Strings());

        var roles = await admin.GetAsync(RolesUrl(student.Id)).ExpectJson();
        Assert.Contains("Staff", roles.GetProperty("roles").Strings());
    }

    [Fact]
    public async Task Granted_role_works_after_the_person_logs_in_again()
    {
        var admin = await _api.AdminAsync();
        var student = await _api.NewStudentAsync();

        // Antes: aluno não vê a lista de perfis da equipe
        await student.Client.GetAsync("/Profiles").Expect(HttpStatusCode.Forbidden);

        await admin.PutAsync(RolesUrl(student.Id, "Staff"), null).Expect(HttpStatusCode.OK);

        var again = await _api.LoginAsync(student.Email, ApiFactory.DefaultPassword);
        await again.GetAsync("/Profiles").Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Role_name_is_not_case_sensitive()
    {
        var admin = await _api.AdminAsync();
        var student = await _api.NewStudentAsync();

        var result = await admin.PutAsync(RolesUrl(student.Id, "support"), null).ExpectJson();

        Assert.Contains("Support", result.GetProperty("roles").Strings());
    }

    [Fact]
    public async Task Granting_the_same_role_twice_changes_nothing()
    {
        var admin = await _api.AdminAsync();
        var student = await _api.NewStudentAsync();

        await admin.PutAsync(RolesUrl(student.Id, "Staff"), null).Expect(HttpStatusCode.OK);
        var second = await admin.PutAsync(RolesUrl(student.Id, "Staff"), null).ExpectJson();

        Assert.Single(second.GetProperty("roles").Strings(), r => r == "Staff");
    }

    [Theory]
    [InlineData("Student")]
    [InlineData("Boss")]
    public async Task Unknown_or_unmanaged_role_is_rejected(string role)
    {
        var admin = await _api.AdminAsync();
        var student = await _api.NewStudentAsync();

        await admin.PutAsync(RolesUrl(student.Id, role), null).Expect(HttpStatusCode.BadRequest);
        await admin.DeleteAsync(RolesUrl(student.Id, role)).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Unknown_user_returns_not_found()
    {
        var admin = await _api.AdminAsync();
        var missing = Guid.NewGuid();

        await admin.GetAsync(RolesUrl(missing)).Expect(HttpStatusCode.NotFound);
        await admin.PutAsync(RolesUrl(missing, "Staff"), null).Expect(HttpStatusCode.NotFound);
        await admin.DeleteAsync(RolesUrl(missing, "Staff")).Expect(HttpStatusCode.NotFound);
    }

    // ---------- Tirar papel ----------

    [Fact]
    public async Task Admin_can_remove_a_role()
    {
        var admin = await _api.AdminAsync();
        var staff = await _api.NewStaffAsync();

        var result = await admin.DeleteAsync(RolesUrl(staff.Id, "Staff")).ExpectJson();

        Assert.DoesNotContain("Staff", result.GetProperty("roles").Strings());
    }

    [Fact]
    public async Task Removing_a_role_the_person_does_not_have_changes_nothing()
    {
        var admin = await _api.AdminAsync();
        var student = await _api.NewStudentAsync();

        await admin.DeleteAsync(RolesUrl(student.Id, "Staff")).Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Another_admin_can_be_demoted_when_there_is_more_than_one()
    {
        var admin = await _api.AdminAsync();
        var other = await _api.NewUserAsync(Roles.Admin);

        var result = await admin.DeleteAsync(RolesUrl(other.Id, "Admin")).ExpectJson();

        Assert.DoesNotContain("Admin", result.GetProperty("roles").Strings());
    }

    [Fact]
    public async Task The_last_active_admin_cannot_be_demoted()
    {
        var admin = await _api.AdminAsync();
        var adminId = (await admin.GetAsync("/Profile").ExpectJson()).GuidOf("id");

        // Deixa só o admin da API: tira o papel de todos os outros admins criados por outros testes
        await _api.WithDbAsync(async context =>
        {
            var adminRoleId = context.Roles.Single(r => r.Name == Roles.Admin).Id;
            var others = context.UserRoles.Where(ur => ur.RoleId == adminRoleId && ur.UserId != adminId).ToList();
            context.UserRoles.RemoveRange(others);
            await context.SaveChangesAsync();
        });

        await admin.DeleteAsync(RolesUrl(adminId, "Admin")).Expect(HttpStatusCode.Conflict);

        var roles = await admin.GetAsync(RolesUrl(adminId)).ExpectJson();
        Assert.Contains("Admin", roles.GetProperty("roles").Strings());
    }

    // ---------- Quem pode ----------

    [Fact]
    public async Task Only_admin_can_manage_roles()
    {
        var target = await _api.NewStudentAsync();
        var staff = await _api.NewStaffAsync();
        var student = await _api.NewStudentAsync();

        foreach (var client in new[] { staff.Client, student.Client })
        {
            await client.GetAsync(RolesUrl(target.Id)).Expect(HttpStatusCode.Forbidden);
            await client.PutAsync(RolesUrl(target.Id, "Staff"), null).Expect(HttpStatusCode.Forbidden);
            await client.DeleteAsync(RolesUrl(target.Id, "Staff")).Expect(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task Managing_roles_requires_login()
    {
        var target = await _api.NewStudentAsync();
        var anonymous = _api.Anonymous();

        await anonymous.GetAsync(RolesUrl(target.Id)).Expect(HttpStatusCode.Unauthorized);
        await anonymous.PutAsync(RolesUrl(target.Id, "Staff"), null).Expect(HttpStatusCode.Unauthorized);
        await anonymous.DeleteAsync(RolesUrl(target.Id, "Staff")).Expect(HttpStatusCode.Unauthorized);
    }
}
