namespace MyCourseAPI.Tests.Tests;

// Aulas: catálogo do aluno (com trava por plano) e painel da equipe
[Collection(ApiCollection.Name)]
public class VideosTests
{
    private readonly ApiFactory _api;
    public VideosTests(ApiFactory api) => _api = api;

    private static object Body(int topicId, string? title = null, string? url = null, int order = 0) => new
    {
        title = title ?? TestData.Unique("Aula"),
        description = "Descrição",
        url = url ?? "https://exemplo.com/video",
        order,
        topicId
    };

    // ---------- Criar (painel) ----------

    [Fact]
    public async Task Admin_creates_a_lesson_at_the_end_of_the_order()
    {
        var admin = await _api.AdminAsync();
        var topicId = await _api.TopicIdAsync(Matters.Matemática);

        var first = await admin.PostAsJsonAsync("/Controlpanel/Lessons", Body(topicId)).ExpectJson();
        var second = await admin.PostAsJsonAsync("/Controlpanel/Lessons", Body(topicId)).ExpectJson();

        Assert.Equal(first.Int("order") + 1, second.Int("order"));
    }

    [Fact]
    public async Task Staff_can_create_a_lesson()
    {
        var staff = await _api.NewStaffAsync();
        var topicId = await _api.TopicIdAsync(Matters.Matemática);

        await staff.Client.PostAsJsonAsync("/Controlpanel/Lessons", Body(topicId)).Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Creating_a_lesson_in_position_1_pushes_the_others_down()
    {
        var admin = await _api.AdminAsync();
        var topicId = await _api.TopicIdAsync(Matters.Matemática);
        var existing = await admin.PostAsJsonAsync("/Controlpanel/Lessons", Body(topicId)).ExpectJson();
        var existingOrder = existing.Int("order");

        var created = await admin.PostAsJsonAsync("/Controlpanel/Lessons", Body(topicId, order: 1)).ExpectJson();

        Assert.Equal(1, created.Int("order"));
        var panel = await admin.GetAsync("/Controlpanel/Lessons").ExpectJson();
        Assert.Equal(existingOrder + 1, panel.ById(existing.GuidOf("id")).Int("order"));
    }

    [Fact]
    public async Task Create_lesson_rejects_blank_title()
    {
        var admin = await _api.AdminAsync();
        var topicId = await _api.TopicIdAsync(Matters.Matemática);

        await admin.PostAsJsonAsync("/Controlpanel/Lessons", Body(topicId, title: " ")).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_lesson_rejects_blank_url()
    {
        var admin = await _api.AdminAsync();
        var topicId = await _api.TopicIdAsync(Matters.Matemática);

        await admin.PostAsJsonAsync("/Controlpanel/Lessons", Body(topicId, url: "")).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_lesson_rejects_unknown_topic()
    {
        var admin = await _api.AdminAsync();

        await admin.PostAsJsonAsync("/Controlpanel/Lessons", Body(999999)).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Student_cannot_create_a_lesson_and_anonymous_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync("/Controlpanel/Lessons", Body(1)).Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().PostAsJsonAsync("/Controlpanel/Lessons", Body(1)).Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Painel: listar, editar, apagar ----------

    [Fact]
    public async Task Panel_list_shows_topic_branch_and_matter_names()
    {
        var admin = await _api.AdminAsync();
        var topicId = await _api.TopicIdAsync(Matters.Física);
        var lessonId = await _api.CreateLessonAsync(topicId);

        var panel = await admin.GetAsync("/Controlpanel/Lessons").ExpectJson();

        var lesson = panel.ById(lessonId);
        Assert.False(string.IsNullOrWhiteSpace(lesson.Str("topicName")));
        Assert.False(string.IsNullOrWhiteSpace(lesson.Str("branchName")));
        Assert.Equal("Física", lesson.Str("matter"));
    }

    [Fact]
    public async Task Panel_list_is_forbidden_for_students_and_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync("/Controlpanel/Lessons").Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().GetAsync("/Controlpanel/Lessons").Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Edit_lesson_changes_title_url_and_topic()
    {
        var admin = await _api.AdminAsync();
        var mathTopic = await _api.TopicIdAsync(Matters.Matemática);
        var physicsTopic = await _api.TopicIdAsync(Matters.Física);
        var lessonId = await _api.CreateLessonAsync(mathTopic);

        var edited = await admin.PutAsJsonAsync($"/Controlpanel/Lessons/{lessonId}",
            Body(physicsTopic, title: "  Novo título  ", url: "https://exemplo.com/novo")).ExpectJson();

        Assert.Equal("Novo título", edited.Str("title"));
        Assert.Equal("https://exemplo.com/novo", edited.Str("url"));
        Assert.Equal(physicsTopic, edited.Int("topicId"));
    }

    [Fact]
    public async Task Edit_lesson_rejects_unknown_topic()
    {
        var admin = await _api.AdminAsync();
        var lessonId = await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática));

        await admin.PutAsJsonAsync($"/Controlpanel/Lessons/{lessonId}", Body(999999)).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Edit_unknown_lesson_returns_404()
    {
        var admin = await _api.AdminAsync();

        await admin.PutAsJsonAsync($"/Controlpanel/Lessons/{Guid.NewGuid()}", Body(1)).Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Student_cannot_edit_a_lesson_and_anonymous_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PutAsJsonAsync($"/Controlpanel/Lessons/{Guid.NewGuid()}", Body(1)).Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().PutAsJsonAsync($"/Controlpanel/Lessons/{Guid.NewGuid()}", Body(1)).Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Delete_lesson_removes_it()
    {
        var admin = await _api.AdminAsync();
        var lessonId = await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática));

        await admin.DeleteAsync($"/Controlpanel/Lessons/{lessonId}").Expect(HttpStatusCode.OK);

        await admin.GetAsync($"/Lessons/{lessonId}").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_unknown_lesson_returns_404()
    {
        var admin = await _api.AdminAsync();

        await admin.DeleteAsync($"/Controlpanel/Lessons/{Guid.NewGuid()}").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Student_cannot_delete_a_lesson_and_anonymous_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.DeleteAsync($"/Controlpanel/Lessons/{Guid.NewGuid()}").Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().DeleteAsync($"/Controlpanel/Lessons/{Guid.NewGuid()}").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Catálogo do aluno ----------

    [Fact]
    public async Task Catalog_shows_titles_but_hides_the_link_without_a_plan()
    {
        var lessonId = await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática));
        var student = await _api.NewStudentAsync();

        var catalog = await student.Client.GetAsync($"/Lessons?mat={TestData.Q(Matters.Matemática)}").ExpectJson();

        var lesson = catalog.ById(lessonId);
        Assert.True(lesson.Bool("locked"));
        Assert.True(lesson.IsNull("url"));
        Assert.False(string.IsNullOrWhiteSpace(lesson.Str("title")));
    }

    [Fact]
    public async Task Catalog_shows_the_link_with_a_plan_for_that_matter()
    {
        var lessonId = await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática));
        var student = await _api.NewStudentAsync();
        await _api.GrantAccessAsync(student, Matters.Matemática);

        var catalog = await student.Client.GetAsync($"/Lessons?mat={TestData.Q(Matters.Matemática)}").ExpectJson();

        var lesson = catalog.ById(lessonId);
        Assert.False(lesson.Bool("locked"));
        Assert.Equal("https://exemplo.com/video", lesson.Str("url"));
    }

    [Fact]
    public async Task A_plan_for_another_matter_does_not_unlock_the_lesson()
    {
        var lessonId = await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática));
        var student = await _api.NewStudentAsync();
        await _api.GrantAccessAsync(student, Matters.Física);

        var catalog = await student.Client.GetAsync($"/Lessons?mat={TestData.Q(Matters.Matemática)}").ExpectJson();

        Assert.True(catalog.ById(lessonId).Bool("locked"));
    }

    [Fact]
    public async Task Staff_always_sees_the_link()
    {
        var lessonId = await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática));
        var staff = await _api.NewStaffAsync();

        var catalog = await staff.Client.GetAsync($"/Lessons?mat={TestData.Q(Matters.Matemática)}").ExpectJson();

        Assert.False(catalog.ById(lessonId).Bool("locked"));
    }

    [Fact]
    public async Task Catalog_filters_by_topic_and_by_branch()
    {
        var mathBranches = await _api.Anonymous().GetAsync($"/Topics?matter={TestData.Q(Matters.Matemática)}").ExpectJson();
        var withTopics = mathBranches.Items().Where(b => b.GetProperty("topics").Items().Count >= 1).Take(2).ToList();
        Assert.Equal(2, withTopics.Count);   // precisa de 2 áreas com assuntos nos dados iniciais

        var topicA = withTopics[0].GetProperty("topics")[0].Int("id");
        var branchA = withTopics[0].Int("branchId");
        var topicB = withTopics[1].GetProperty("topics")[0].Int("id");
        var lessonA = await _api.CreateLessonAsync(topicA);
        var lessonB = await _api.CreateLessonAsync(topicB);
        var staff = await _api.NewStaffAsync();
        var mat = TestData.Q(Matters.Matemática);

        var byTopic = await staff.Client.GetAsync($"/Lessons?mat={mat}&topicId={topicA}").ExpectJson();
        Assert.True(byTopic.ContainsId(lessonA));
        Assert.False(byTopic.ContainsId(lessonB));

        var byBranch = await staff.Client.GetAsync($"/Lessons?mat={mat}&branchId={branchA}").ExpectJson();
        Assert.True(byBranch.ContainsId(lessonA));
        Assert.False(byBranch.ContainsId(lessonB));
    }

    [Fact]
    public async Task Catalog_includes_topic_and_branch_names()
    {
        var lessonId = await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática));
        var student = await _api.NewStudentAsync();

        var catalog = await student.Client.GetAsync($"/Lessons?mat={TestData.Q(Matters.Matemática)}").ExpectJson();

        var lesson = catalog.ById(lessonId);
        Assert.False(string.IsNullOrWhiteSpace(lesson.Str("topicName")));
        Assert.False(string.IsNullOrWhiteSpace(lesson.Str("branchName")));
    }

    [Fact]
    public async Task Catalog_requires_the_matter_parameter()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync("/Lessons").Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Catalog_requires_login()
    {
        await _api.Anonymous().GetAsync($"/Lessons?mat={TestData.Q(Matters.Matemática)}").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Uma aula ----------

    [Fact]
    public async Task Get_lesson_without_a_plan_returns_403()
    {
        var lessonId = await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática));
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync($"/Lessons/{lessonId}").Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Get_lesson_with_a_plan_returns_the_link_and_names()
    {
        var lessonId = await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática));
        var student = await _api.NewStudentAsync();
        await _api.GrantAccessAsync(student, Matters.Matemática);

        var lesson = await student.Client.GetAsync($"/Lessons/{lessonId}").ExpectJson();

        Assert.Equal("https://exemplo.com/video", lesson.Str("url"));
        Assert.False(string.IsNullOrWhiteSpace(lesson.Str("topicName")));
        Assert.False(string.IsNullOrWhiteSpace(lesson.Str("branchName")));
    }

    [Fact]
    public async Task Get_unknown_lesson_returns_404_and_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync($"/Lessons/{Guid.NewGuid()}").Expect(HttpStatusCode.NotFound);
        await _api.Anonymous().GetAsync($"/Lessons/{Guid.NewGuid()}").Expect(HttpStatusCode.Unauthorized);
    }
}
