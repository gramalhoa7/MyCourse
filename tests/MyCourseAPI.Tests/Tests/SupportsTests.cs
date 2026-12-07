namespace MyCourseAPI.Tests.Tests;

// Chamados de suporte do aluno
[Collection(ApiCollection.Name)]
public class SupportsTests
{
    private readonly ApiFactory _api;
    public SupportsTests(ApiFactory api) => _api = api;

    private async Task<Guid> CreateSupportAsync(TestUser user, int subjectId, string text = "Preciso de ajuda")
    {
        var json = await user.Client.PostAsJsonAsync("/Supports", new { subjectId, text }).ExpectJson(HttpStatusCode.Created);
        return json.GuidOf("id");
    }

    // ---------- Criar ----------

    [Fact]
    public async Task Create_support_returns_201_with_an_initial_status()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var student = await _api.NewStudentAsync();

        var created = await student.Client.PostAsJsonAsync("/Supports", new { subjectId, text = "Meu acesso não abre" })
            .ExpectJson(HttpStatusCode.Created);

        Assert.Equal("Meu acesso não abre", created.Str("text"));
        Assert.False(string.IsNullOrWhiteSpace(created.Str("status")));
        Assert.Equal(student.Id, created.GuidOf("userId"));
    }

    [Fact]
    public async Task Create_support_with_unknown_subject_returns_404()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync("/Supports", new { subjectId = 999999, text = "Oi" })
            .Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_support_rejects_blank_text()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync("/Supports", new { subjectId, text = "  " }).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_support_rejects_text_over_10000_characters()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync("/Supports", new { subjectId, text = new string('a', 10001) })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_support_requires_login()
    {
        await _api.Anonymous().PostAsJsonAsync("/Supports", new { subjectId = 1, text = "Oi" })
            .Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Ler ----------

    [Fact]
    public async Task List_shows_only_my_supports()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var mine = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        var id = await CreateSupportAsync(mine, subjectId);

        var myList = await mine.Client.GetAsync("/Supports").ExpectJson();
        var otherList = await other.Client.GetAsync("/Supports").ExpectJson();

        Assert.True(myList.ContainsId(id));
        Assert.False(otherList.ContainsId(id));
    }

    [Fact]
    public async Task List_requires_login()
    {
        await _api.Anonymous().GetAsync("/Supports").Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_one_support_returns_it_with_its_subject()
    {
        var subjectId = await _api.CreateSubjectAsync("Certificado");
        var student = await _api.NewStudentAsync();
        var id = await CreateSupportAsync(student, subjectId);

        var support = await student.Client.GetAsync($"/Supports/{id}").ExpectJson();

        Assert.Equal("Certificado", support.GetProperty("subject").Str("subject"));
    }

    [Fact]
    public async Task Get_support_of_another_student_returns_404()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var owner = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        var id = await CreateSupportAsync(owner, subjectId);

        await other.Client.GetAsync($"/Supports/{id}").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Get_support_requires_login()
    {
        await _api.Anonymous().GetAsync($"/Supports/{Guid.NewGuid()}").Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task All_supports_is_for_the_support_team_only()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var student = await _api.NewStudentAsync();
        var support = await _api.NewSupportAsync();
        var id = await CreateSupportAsync(student, subjectId);

        await student.Client.GetAsync("/Supports/All").Expect(HttpStatusCode.Forbidden);

        var all = await support.Client.GetAsync("/Supports/All").ExpectJson();
        Assert.True(all.ContainsId(id));
    }

    [Fact]
    public async Task All_supports_requires_login()
    {
        await _api.Anonymous().GetAsync("/Supports/All").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Editar ----------

    [Fact]
    public async Task Edit_support_changes_the_text()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var student = await _api.NewStudentAsync();
        var id = await CreateSupportAsync(student, subjectId, "Texto antigo");

        var edited = await student.Client.PutAsJsonAsync($"/Supports/{id}", new { subjectId, text = "Texto novo" }).ExpectJson();

        Assert.Equal("Texto novo", edited.Str("text"));
    }

    [Fact]
    public async Task Edit_support_of_another_student_returns_404()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var owner = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        var id = await CreateSupportAsync(owner, subjectId);

        await other.Client.PutAsJsonAsync($"/Supports/{id}", new { subjectId, text = "Invadindo" })
            .Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Edit_support_with_unknown_subject_returns_404()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var student = await _api.NewStudentAsync();
        var id = await CreateSupportAsync(student, subjectId);

        await student.Client.PutAsJsonAsync($"/Supports/{id}", new { subjectId = 999999, text = "Oi" })
            .Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Edit_support_rejects_blank_text()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var student = await _api.NewStudentAsync();
        var id = await CreateSupportAsync(student, subjectId);

        await student.Client.PutAsJsonAsync($"/Supports/{id}", new { subjectId, text = "" }).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Edit_support_requires_login()
    {
        await _api.Anonymous().PutAsJsonAsync($"/Supports/{Guid.NewGuid()}", new { subjectId = 1, text = "Oi" })
            .Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Apagar ----------

    [Fact]
    public async Task Delete_support_hides_it_afterwards()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var student = await _api.NewStudentAsync();
        var id = await CreateSupportAsync(student, subjectId);

        await student.Client.DeleteAsync($"/Supports/{id}").Expect(HttpStatusCode.OK);

        await student.Client.GetAsync($"/Supports/{id}").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_support_of_another_student_returns_404()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var owner = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        var id = await CreateSupportAsync(owner, subjectId);

        await other.Client.DeleteAsync($"/Supports/{id}").Expect(HttpStatusCode.NotFound);
        await owner.Client.GetAsync($"/Supports/{id}").Expect(HttpStatusCode.OK);   // continua lá
    }

    [Fact]
    public async Task Delete_support_requires_login()
    {
        await _api.Anonymous().DeleteAsync($"/Supports/{Guid.NewGuid()}").Expect(HttpStatusCode.Unauthorized);
    }
}
