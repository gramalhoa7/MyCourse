namespace MyCourseAPI.Tests.Tests;

// Perfil, foto, listagem para a equipe e ativar/desativar contas
[Collection(ApiCollection.Name)]
public class ProfileTests
{
    private readonly ApiFactory _api;
    public ProfileTests(ApiFactory api) => _api = api;

    private static object FullProfile(string name = "Maria Silva", string city = "Fortaleza") => new
    {
        name,
        birthDate = "2000-05-10",
        city,
        state = "CE",
        educationalLevel = "Complete_Medium",
        objective = "Enem",
        phoneNumber = "(85) 99999-0000"
    };

    // ---------- Ver perfil ----------

    [Fact]
    public async Task Get_profile_returns_my_data_without_sensitive_fields()
    {
        var user = await _api.NewStudentAsync();

        var profile = await user.Client.GetAsync("/Profile").ExpectJson();

        Assert.Equal(user.Email, profile.Str("email"));
        Assert.Equal("Active", profile.Str("status"));
        Assert.False(profile.Has("passwordHash"));
        Assert.False(profile.Has("securityStamp"));
    }

    [Fact]
    public async Task Get_profile_requires_login()
    {
        await _api.Anonymous().GetAsync("/Profile").Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_roles_shows_roles_from_database_and_from_token()
    {
        var staff = await _api.NewStaffAsync();

        var roles = await staff.Client.GetAsync("/Profile/Roles").ExpectJson();

        Assert.Contains("Staff", roles.GetProperty("inDatabase").Strings());
        Assert.Contains("Staff", roles.GetProperty("inToken").Strings());
    }

    [Fact]
    public async Task Get_roles_requires_login()
    {
        await _api.Anonymous().GetAsync("/Profile/Roles").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Editar perfil (PUT) ----------

    [Fact]
    public async Task Put_profile_replaces_data_and_calculates_age()
    {
        var user = await _api.NewStudentAsync();

        var profile = await user.Client.PutAsJsonAsync("/Profile", FullProfile()).ExpectJson();

        Assert.Equal("Maria Silva", profile.Str("name"));
        Assert.Equal("Fortaleza", profile.Str("city"));
        Assert.Equal("Enem", profile.Str("objective"));
        Assert.True(profile.Int("age") >= 25);   // nasceu em 2000
    }

    [Fact]
    public async Task Put_profile_rejects_blank_name()
    {
        var user = await _api.NewStudentAsync();

        await user.Client.PutAsJsonAsync("/Profile", FullProfile(name: "  ")).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Put_profile_rejects_blank_city()
    {
        var user = await _api.NewStudentAsync();

        await user.Client.PutAsJsonAsync("/Profile", FullProfile(city: "")).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Put_profile_rejects_birth_date_in_the_future()
    {
        var user = await _api.NewStudentAsync();
        var future = DateTime.UtcNow.AddDays(10).ToString("yyyy-MM-dd");

        await user.Client.PutAsJsonAsync("/Profile", new { name = "Ana", birthDate = future, city = "X", state = "CE" })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Put_profile_rejects_invalid_phone()
    {
        var user = await _api.NewStudentAsync();

        await user.Client.PutAsJsonAsync("/Profile", new
        {
            name = "Ana", birthDate = "2000-01-01", city = "X", state = "CE", phoneNumber = "abc"
        }).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Put_profile_requires_login()
    {
        await _api.Anonymous().PutAsJsonAsync("/Profile", FullProfile()).Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Editar perfil (PATCH) ----------

    [Fact]
    public async Task Patch_profile_changes_only_the_sent_fields()
    {
        var user = await _api.NewStudentAsync();
        await user.Client.PutAsJsonAsync("/Profile", FullProfile()).Expect(HttpStatusCode.OK);

        var profile = await user.Client.PatchJsonAsync("/Profile", new { city = "Recife" }).ExpectJson();

        Assert.Equal("Recife", profile.Str("city"));
        Assert.Equal("Maria Silva", profile.Str("name"));   // não mexeu
    }

    [Fact]
    public async Task Patch_profile_rejects_invalid_objective()
    {
        var user = await _api.NewStudentAsync();

        await user.Client.PatchJsonAsync("/Profile", new { objective = 99 }).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Patch_profile_requires_login()
    {
        await _api.Anonymous().PatchJsonAsync("/Profile", new { city = "X" }).Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Perfil de outras pessoas ----------

    [Fact]
    public async Task Another_student_sees_only_the_public_profile()
    {
        var a = await _api.NewStudentAsync();
        var b = await _api.NewStudentAsync();

        var profile = await a.Client.GetAsync($"/Profile/{b.Id}").ExpectJson();

        Assert.True(profile.Has("name"));
        Assert.False(profile.Has("email"));
        Assert.False(profile.Has("phoneNumber"));
    }

    [Fact]
    public async Task Owner_sees_the_full_profile_by_id()
    {
        var user = await _api.NewStudentAsync();

        var profile = await user.Client.GetAsync($"/Profile/{user.Id}").ExpectJson();

        Assert.Equal(user.Email, profile.Str("email"));
    }

    [Fact]
    public async Task Support_team_sees_the_full_profile_of_a_student()
    {
        var support = await _api.NewSupportAsync();
        var student = await _api.NewStudentAsync();

        var profile = await support.Client.GetAsync($"/Profile/{student.Id}").ExpectJson();

        Assert.Equal(student.Email, profile.Str("email"));
    }

    [Fact]
    public async Task Get_profile_of_unknown_id_returns_404()
    {
        var user = await _api.NewStudentAsync();

        await user.Client.GetAsync($"/Profile/{Guid.NewGuid()}").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Get_profile_by_id_requires_login()
    {
        await _api.Anonymous().GetAsync($"/Profile/{Guid.NewGuid()}").Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Inactive_account_is_hidden_from_other_students()
    {
        var staff = await _api.NewStaffAsync();
        var target = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();

        await staff.Client.DeleteAsync($"/Profile/{target.Id}").Expect(HttpStatusCode.NoContent);

        await other.Client.GetAsync($"/Profile/{target.Id}").Expect(HttpStatusCode.NotFound);
    }

    // ---------- Lista para a equipe ----------

    [Fact]
    public async Task Profiles_list_is_forbidden_for_students()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync("/Profiles").Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Profiles_list_requires_login()
    {
        await _api.Anonymous().GetAsync("/Profiles").Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Profiles_list_works_for_support_with_search_and_paging()
    {
        var support = await _api.NewSupportAsync();
        var student = await _api.NewStudentAsync();

        var all = await support.Client.GetAsync("/Profiles").ExpectJson();
        Assert.True(all.Int("total") >= 2);

        var search = await support.Client.GetAsync($"/Profiles?search={Uri.EscapeDataString(student.Email)}").ExpectJson();
        Assert.Equal(1, search.Int("total"));
        Assert.Equal(student.Email, search.GetProperty("items")[0].Str("email"));

        var paged = await support.Client.GetAsync("/Profiles?pageSize=1").ExpectJson();
        Assert.Single(paged.GetProperty("items").Items());
        Assert.Equal(1, paged.Int("pageSize"));
    }

    // ---------- Foto ----------

    [Fact]
    public async Task Upload_photo_saves_the_file_and_it_can_be_downloaded()
    {
        var user = await _api.NewStudentAsync();

        var result = await user.Client
            .PostAsync("/Profile/Photo", TestData.FileForm(TestData.PngBytes(), "foto.png", "image/png"))
            .ExpectJson();
        var url = result.Str("profilePhoto");
        Assert.StartsWith("/uploads/profiles/", url);

        // A foto fica pública em /uploads/...
        var file = await _api.Anonymous().GetAsync(url).Expect(HttpStatusCode.OK);
        Assert.Equal("image/png", file.Content.Headers.ContentType?.MediaType);

        // E o perfil passa a apontar para ela
        var profile = await user.Client.GetAsync("/Profile").ExpectJson();
        Assert.Equal(url, profile.Str("profilePhoto"));
    }

    [Fact]
    public async Task Upload_photo_rejects_files_that_are_not_images()
    {
        var user = await _api.NewStudentAsync();
        var fake = System.Text.Encoding.UTF8.GetBytes("isso é só texto, não é uma imagem");

        await user.Client.PostAsync("/Profile/Photo", TestData.FileForm(fake, "foto.png", "image/png"))
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Upload_photo_rejects_files_over_2MB()
    {
        var user = await _api.NewStudentAsync();
        var big = TestData.PngBytes(2 * 1024 * 1024 + 1);

        await user.Client.PostAsync("/Profile/Photo", TestData.FileForm(big, "grande.png", "image/png"))
            .Expect(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task Upload_photo_requires_login()
    {
        await _api.Anonymous()
            .PostAsync("/Profile/Photo", TestData.FileForm(TestData.PngBytes(), "foto.png", "image/png"))
            .Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Uploading_a_new_photo_deletes_the_old_one()
    {
        var user = await _api.NewStudentAsync();

        var first = (await user.Client
            .PostAsync("/Profile/Photo", TestData.FileForm(TestData.PngBytes(), "a.png", "image/png"))
            .ExpectJson()).Str("profilePhoto");
        var second = (await user.Client
            .PostAsync("/Profile/Photo", TestData.FileForm(TestData.PngBytes(80), "b.png", "image/png"))
            .ExpectJson()).Str("profilePhoto");

        Assert.NotEqual(first, second);
        await _api.Anonymous().GetAsync(first).Expect(HttpStatusCode.NotFound);
        await _api.Anonymous().GetAsync(second).Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Delete_photo_clears_the_profile_and_removes_the_file()
    {
        var user = await _api.NewStudentAsync();
        var url = (await user.Client
            .PostAsync("/Profile/Photo", TestData.FileForm(TestData.PngBytes(), "foto.png", "image/png"))
            .ExpectJson()).Str("profilePhoto");

        await user.Client.DeleteAsync("/Profile/Photo").Expect(HttpStatusCode.NoContent);

        var profile = await user.Client.GetAsync("/Profile").ExpectJson();
        Assert.True(profile.IsNull("profilePhoto"));
        await _api.Anonymous().GetAsync(url).Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_photo_requires_login()
    {
        await _api.Anonymous().DeleteAsync("/Profile/Photo").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Desativar e reativar contas ----------

    [Fact]
    public async Task Deleting_my_own_account_blocks_the_old_token_and_new_logins()
    {
        var user = await _api.NewStudentAsync();

        await user.Client.DeleteAsync("/Profile").Expect(HttpStatusCode.NoContent);

        // O token que já existia para de valer na hora (ActiveUserMiddleware)...
        await user.Client.GetAsync("/Profile").Expect(HttpStatusCode.Unauthorized);

        // ...e não dá para entrar de novo
        await _api.Anonymous().PostAsJsonAsync("/login", new { email = user.Email, password = ApiFactory.DefaultPassword })
            .Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Deleting_my_own_account_requires_login()
    {
        await _api.Anonymous().DeleteAsync("/Profile").Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Staff_can_deactivate_and_reactivate_a_student()
    {
        var staff = await _api.NewStaffAsync();
        var student = await _api.NewStudentAsync();

        await staff.Client.DeleteAsync($"/Profile/{student.Id}").Expect(HttpStatusCode.NoContent);
        await student.Client.GetAsync("/Profile").Expect(HttpStatusCode.Unauthorized);
        await _api.Anonymous().PostAsJsonAsync("/login", new { email = student.Email, password = ApiFactory.DefaultPassword })
            .Expect(HttpStatusCode.Unauthorized);

        await staff.Client.PostEmptyAsync($"/Profile/{student.Id}/Reactivate").Expect(HttpStatusCode.NoContent);

        var back = await _api.LoginAsync(student.Email, ApiFactory.DefaultPassword);
        var profile = await back.GetAsync("/Profile").ExpectJson();
        Assert.Equal("Active", profile.Str("status"));
    }

    [Fact]
    public async Task Student_cannot_deactivate_or_reactivate_other_accounts()
    {
        var student = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();

        await student.Client.DeleteAsync($"/Profile/{other.Id}").Expect(HttpStatusCode.Forbidden);
        await student.Client.PostEmptyAsync($"/Profile/{other.Id}/Reactivate").Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Staff_cannot_deactivate_an_admin()
    {
        var admin = await _api.AdminAsync();
        var adminId = (await admin.GetAsync("/Profile").ExpectJson()).GuidOf("id");
        var staff = await _api.NewStaffAsync();

        await staff.Client.DeleteAsync($"/Profile/{adminId}").Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Deactivate_and_reactivate_unknown_account_return_404()
    {
        var admin = await _api.AdminAsync();

        await admin.DeleteAsync($"/Profile/{Guid.NewGuid()}").Expect(HttpStatusCode.NotFound);
        await admin.PostEmptyAsync($"/Profile/{Guid.NewGuid()}/Reactivate").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Deactivate_and_reactivate_require_login()
    {
        await _api.Anonymous().DeleteAsync($"/Profile/{Guid.NewGuid()}").Expect(HttpStatusCode.Unauthorized);
        await _api.Anonymous().PostEmptyAsync($"/Profile/{Guid.NewGuid()}/Reactivate").Expect(HttpStatusCode.Unauthorized);
    }
}
