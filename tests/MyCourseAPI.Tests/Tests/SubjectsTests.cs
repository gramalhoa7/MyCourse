namespace MyCourseAPI.Tests.Tests;

// Assuntos dos chamados de suporte
[Collection(ApiCollection.Name)]
public class SubjectsTests
{
    private readonly ApiFactory _api;
    public SubjectsTests(ApiFactory api) => _api = api;

    [Fact]
    public async Task Get_subjects_is_public()
    {
        var id = await _api.CreateSubjectAsync("Pagamento");

        var list = await _api.Anonymous().GetAsync("/Subjects").ExpectJson();

        Assert.Equal("Pagamento", list.ById(id).Str("subject"));
    }

    [Fact]
    public async Task Admin_creates_a_subject_and_the_text_is_trimmed()
    {
        var admin = await _api.AdminAsync();

        var created = await admin.PostAsJsonAsync("/Subjects", new { subject = "  Dúvida de acesso  " })
            .ExpectJson(HttpStatusCode.Created);

        Assert.Equal("Dúvida de acesso", created.Str("subject"));
    }

    [Fact]
    public async Task Support_team_can_create_a_subject()
    {
        var support = await _api.NewSupportAsync();

        await support.Client.PostAsJsonAsync("/Subjects", new { subject = TestData.Unique("Assunto") })
            .Expect(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Create_subject_rejects_blank_text()
    {
        var admin = await _api.AdminAsync();

        await admin.PostAsJsonAsync("/Subjects", new { subject = "   " }).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Student_cannot_create_a_subject()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync("/Subjects", new { subject = "Hack" }).Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Create_subject_requires_login()
    {
        await _api.Anonymous().PostAsJsonAsync("/Subjects", new { subject = "X" }).Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Staff_can_delete_a_subject()
    {
        var id = await _api.CreateSubjectAsync();
        var staff = await _api.NewStaffAsync();

        await staff.Client.DeleteAsync($"/Subjects/{id}").Expect(HttpStatusCode.OK);

        var list = await _api.Anonymous().GetAsync("/Subjects").ExpectJson();
        Assert.False(list.ContainsId(id));
    }

    [Fact]
    public async Task Delete_unknown_subject_returns_404()
    {
        var admin = await _api.AdminAsync();

        await admin.DeleteAsync("/Subjects/999999").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Student_cannot_delete_a_subject()
    {
        var id = await _api.CreateSubjectAsync();
        var student = await _api.NewStudentAsync();

        await student.Client.DeleteAsync($"/Subjects/{id}").Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Delete_subject_requires_login()
    {
        await _api.Anonymous().DeleteAsync("/Subjects/1").Expect(HttpStatusCode.Unauthorized);
    }
}
