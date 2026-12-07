namespace MyCourseAPI.Tests.Tests;

// Listas de questões: oficiais (equipe), personalizadas (aluno), resoluções e PDF
[Collection(ApiCollection.Name)]
public class ListsTests
{
    private readonly ApiFactory _api;
    public ListsTests(ApiFactory api) => _api = api;

    private async Task<List<int>> NewQuestionsAsync(Matters matter, int count)
    {
        var topicId = await _api.TopicIdAsync(matter);
        var ids = new List<int>();
        for (var i = 0; i < count; i++) ids.Add(await _api.CreateQuestionAsync(topicId));
        return ids;
    }

    private static object Body(Matters matter, IEnumerable<int> questionIds, string? title = null, string[]? objectives = null, bool preList = false) => new
    {
        title = title ?? TestData.Unique("Lista"),
        description = "Descrição",
        matter = matter.ToString(),
        preList,
        objectives = objectives ?? Array.Empty<string>(),
        questionIds = questionIds.ToArray()
    };

    // Aluno com plano da matéria
    private async Task<TestUser> StudentWithAccessAsync(Matters matter)
    {
        var student = await _api.NewStudentAsync();
        await _api.GrantAccessAsync(student, matter);
        return student;
    }

    // ---------- Criar lista oficial ----------

    [Fact]
    public async Task Staff_creates_a_list()
    {
        var staff = await _api.NewStaffAsync();
        var questions = await NewQuestionsAsync(Matters.Matemática, 2);

        var list = await staff.Client.PostAsJsonAsync("/Lists", Body(Matters.Matemática, questions, "Lista de frações")).ExpectJson();

        Assert.Equal("Lista de frações", list.Str("title"));
        Assert.Equal(2, list.Int("questions"));
    }

    [Fact]
    public async Task Create_list_rejects_invalid_data()
    {
        var staff = await _api.NewStaffAsync();
        var math = await NewQuestionsAsync(Matters.Matemática, 1);
        var physics = await NewQuestionsAsync(Matters.Física, 1);

        await staff.Client.PostAsJsonAsync("/Lists", Body(Matters.Matemática, math, title: " ")).Expect(HttpStatusCode.BadRequest);
        await staff.Client.PostAsJsonAsync("/Lists", Body(Matters.Matemática, Array.Empty<int>())).Expect(HttpStatusCode.BadRequest);
        await staff.Client.PostAsJsonAsync("/Lists", Body(Matters.Matemática, new[] { math[0], math[0] })).Expect(HttpStatusCode.BadRequest);
        await staff.Client.PostAsJsonAsync("/Lists", Body(Matters.Matemática, new[] { 999999 })).Expect(HttpStatusCode.BadRequest);
        await staff.Client.PostAsJsonAsync("/Lists", Body(Matters.Matemática, physics)).Expect(HttpStatusCode.BadRequest);   // questão de outra matéria
        await staff.Client.PostAsJsonAsync("/Lists", Body(Matters.Matemática, math, title: new string('a', 151))).Expect(HttpStatusCode.BadRequest);
        await staff.Client.PostAsJsonAsync("/Lists", new { title = "x", matter = 99, questionIds = math }).Expect(HttpStatusCode.BadRequest);
        await staff.Client.PostAsJsonAsync("/Lists", new { title = "x", matter = "Matemática", objectives = new[] { 99 }, questionIds = math })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Student_cannot_create_an_official_list_and_anonymous_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync("/Lists", Body(Matters.Matemática, new[] { 1 })).Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().PostAsJsonAsync("/Lists", Body(Matters.Matemática, new[] { 1 })).Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Listar ----------

    [Fact]
    public async Task Student_sees_official_lists_without_needing_a_plan()
    {
        var questions = await NewQuestionsAsync(Matters.Matemática, 1);
        var listId = await _api.CreateListAsync(Matters.Matemática, questions);
        var student = await _api.NewStudentAsync();

        var lists = await student.Client.GetAsync("/Lists").ExpectJson();

        Assert.True(lists.ContainsId(listId));
    }

    [Fact]
    public async Task List_filters_by_matter_and_pre_list()
    {
        var math = await NewQuestionsAsync(Matters.Matemática, 1);
        var physics = await NewQuestionsAsync(Matters.Física, 1);
        var mathList = await _api.CreateListAsync(Matters.Matemática, math);
        var physicsList = await _api.CreateListAsync(Matters.Física, physics, preList: true);
        var student = await _api.NewStudentAsync();

        var onlyPhysics = await student.Client.GetAsync($"/Lists?matter={TestData.Q(Matters.Física)}").ExpectJson();
        Assert.True(onlyPhysics.ContainsId(physicsList));
        Assert.False(onlyPhysics.ContainsId(mathList));

        var pre = await student.Client.GetAsync("/Lists?preList=true").ExpectJson();
        Assert.True(pre.ContainsId(physicsList));
        Assert.False(pre.ContainsId(mathList));
    }

    [Fact]
    public async Task Lists_for_an_objective_only_show_for_students_with_that_objective()
    {
        var questions = await NewQuestionsAsync(Matters.Matemática, 1);
        var listId = await _api.CreateListAsync(Matters.Matemática, questions, new[] { Objectives.ITA_IME });
        var staff = await _api.NewStaffAsync();
        var withoutObjective = await _api.NewStudentAsync();
        var otherObjective = await _api.NewStudentAsync();
        var matching = await _api.NewStudentAsync();
        await otherObjective.Client.PatchJsonAsync("/Profile", new { objective = "Enem" }).Expect(HttpStatusCode.OK);
        await matching.Client.PatchJsonAsync("/Profile", new { objective = "ITA_IME" }).Expect(HttpStatusCode.OK);

        Assert.False((await withoutObjective.Client.GetAsync("/Lists").ExpectJson()).ContainsId(listId));
        Assert.False((await otherObjective.Client.GetAsync("/Lists").ExpectJson()).ContainsId(listId));
        Assert.True((await matching.Client.GetAsync("/Lists").ExpectJson()).ContainsId(listId));
        Assert.True((await staff.Client.GetAsync("/Lists").ExpectJson()).ContainsId(listId));
    }

    [Fact]
    public async Task List_requires_login()
    {
        await _api.Anonymous().GetAsync("/Lists").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Ver uma lista ----------

    [Fact]
    public async Task Student_with_a_plan_opens_the_list_without_seeing_the_answer_key()
    {
        var questions = await NewQuestionsAsync(Matters.Matemática, 2);
        var listId = await _api.CreateListAsync(Matters.Matemática, questions);
        var student = await StudentWithAccessAsync(Matters.Matemática);

        var list = await student.Client.GetAsync($"/Lists/{listId}").ExpectJson();

        var items = list.GetProperty("questions").Items();
        Assert.Equal(questions, items.Select(q => q.Int("id")).ToList());   // mesma ordem
        Assert.True(list.Bool("isOfficial"));
        Assert.All(items.SelectMany(q => q.GetProperty("alternatives").Items()), a => Assert.False(a.Has("isCorrect")));
    }

    [Fact]
    public async Task Staff_opens_the_list_with_the_answer_key()
    {
        var questions = await NewQuestionsAsync(Matters.Matemática, 1);
        var listId = await _api.CreateListAsync(Matters.Matemática, questions);
        var staff = await _api.NewStaffAsync();

        var list = await staff.Client.GetAsync($"/Lists/{listId}").ExpectJson();

        var alternatives = list.GetProperty("questions")[0].GetProperty("alternatives").Items();
        Assert.Equal(1, alternatives.Count(a => a.Bool("isCorrect")));
    }

    [Fact]
    public async Task Open_list_without_a_plan_returns_403()
    {
        var listId = await _api.CreateListAsync(Matters.Matemática, await NewQuestionsAsync(Matters.Matemática, 1));
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync($"/Lists/{listId}").Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_list_the_student_cannot_see_returns_404_instead_of_revealing_it()
    {
        var listId = await _api.CreateListAsync(Matters.Matemática, await NewQuestionsAsync(Matters.Matemática, 1),
            new[] { Objectives.ITA_IME });
        var student = await StudentWithAccessAsync(Matters.Matemática);   // sem objetivo ITA_IME

        await student.Client.GetAsync($"/Lists/{listId}").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Open_unknown_list_returns_404_and_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync("/Lists/999999").Expect(HttpStatusCode.NotFound);
        await _api.Anonymous().GetAsync("/Lists/1").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Resoluções ----------

    [Fact]
    public async Task Resolutions_show_progress_and_the_last_answer()
    {
        var questions = await NewQuestionsAsync(Matters.Matemática, 2);
        var listId = await _api.CreateListAsync(Matters.Matemática, questions);
        var student = await StudentWithAccessAsync(Matters.Matemática);
        await student.Client.PostAsJsonAsync($"/Questions/{questions[0]}/Answers", new { letter = "A" }).Expect(HttpStatusCode.OK);

        var resolutions = await student.Client.GetAsync($"/Lists/{listId}/Resolutions").ExpectJson();

        Assert.Equal(2, resolutions.Int("total"));
        Assert.Equal(1, resolutions.Int("answered"));

        var answered = resolutions.GetProperty("questions")[0];
        Assert.Equal(1, answered.Int("attempts"));
        Assert.Equal("A", answered.GetProperty("lastAnswer").Str("letter"));
        Assert.Equal("Resolução em texto", answered.Str("resolutionText"));
        Assert.Equal("https://exemplo.com/resolucao", answered.Str("resolutionVideoUrl"));
        Assert.All(answered.GetProperty("alternatives").Items(), a => Assert.False(a.Has("isCorrect")));

        var notAnswered = resolutions.GetProperty("questions")[1];
        Assert.Equal(0, notAnswered.Int("attempts"));
        Assert.Equal(JsonValueKind.Null, notAnswered.GetProperty("lastAnswer").ValueKind);
    }

    [Fact]
    public async Task Resolutions_without_a_plan_return_403()
    {
        var listId = await _api.CreateListAsync(Matters.Matemática, await NewQuestionsAsync(Matters.Matemática, 1));
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync($"/Lists/{listId}/Resolutions").Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Resolutions_of_unknown_list_return_404_and_need_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync("/Lists/999999/Resolutions").Expect(HttpStatusCode.NotFound);
        await _api.Anonymous().GetAsync("/Lists/1/Resolutions").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- PDF ----------

    [Fact]
    public async Task Pdf_is_generated_for_a_student_with_a_plan()
    {
        var listId = await _api.CreateListAsync(Matters.Matemática, await NewQuestionsAsync(Matters.Matemática, 2));
        var student = await StudentWithAccessAsync(Matters.Matemática);

        var response = await student.Client.GetAsync($"/Lists/{listId}/Pdf").Expect(HttpStatusCode.OK);

        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
    }

    [Fact]
    public async Task Pdf_without_a_plan_returns_403()
    {
        var listId = await _api.CreateListAsync(Matters.Matemática, await NewQuestionsAsync(Matters.Matemática, 1));
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync($"/Lists/{listId}/Pdf").Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Pdf_of_unknown_list_returns_404_and_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync("/Lists/999999/Pdf").Expect(HttpStatusCode.NotFound);
        await _api.Anonymous().GetAsync("/Lists/1/Pdf").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Editar lista oficial ----------

    [Fact]
    public async Task Staff_edits_title_and_reorders_the_questions()
    {
        var staff = await _api.NewStaffAsync();
        var questions = await NewQuestionsAsync(Matters.Matemática, 3);
        var listId = await _api.CreateListAsync(Matters.Matemática, questions);
        var reversed = questions.AsEnumerable().Reverse().ToList();

        var edited = await staff.Client.PutAsJsonAsync($"/Lists/{listId}", Body(Matters.Matemática, reversed, "Título novo")).ExpectJson();
        Assert.Equal("Título novo", edited.Str("title"));

        var list = await staff.Client.GetAsync($"/Lists/{listId}").ExpectJson();
        Assert.Equal(reversed, list.GetProperty("questions").Items().Select(q => q.Int("id")).ToList());
    }

    [Fact]
    public async Task Staff_edits_the_objectives_of_a_list()
    {
        var staff = await _api.NewStaffAsync();
        var questions = await NewQuestionsAsync(Matters.Matemática, 1);
        var listId = await _api.CreateListAsync(Matters.Matemática, questions, new[] { Objectives.Enem });

        await staff.Client.PutAsJsonAsync($"/Lists/{listId}", Body(Matters.Matemática, questions, objectives: new[] { "ITA_IME" }))
            .Expect(HttpStatusCode.OK);

        var lists = await staff.Client.GetAsync("/Lists").ExpectJson();
        Assert.Equal(new[] { "ITA_IME" }, lists.ById(listId).GetProperty("objectives").Strings());
    }

    [Fact]
    public async Task Edit_list_rejects_invalid_data()
    {
        var staff = await _api.NewStaffAsync();
        var questions = await NewQuestionsAsync(Matters.Matemática, 1);
        var listId = await _api.CreateListAsync(Matters.Matemática, questions);

        await staff.Client.PutAsJsonAsync($"/Lists/{listId}", Body(Matters.Matemática, Array.Empty<int>())).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Edit_unknown_list_returns_404()
    {
        var staff = await _api.NewStaffAsync();
        var questions = await NewQuestionsAsync(Matters.Matemática, 1);

        await staff.Client.PutAsJsonAsync("/Lists/999999", Body(Matters.Matemática, questions)).Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Staff_cannot_edit_a_students_custom_list()
    {
        await NewQuestionsAsync(Matters.Matemática, 2);
        var student = await StudentWithAccessAsync(Matters.Matemática);
        var custom = await student.Client.PostAsJsonAsync("/Lists/Custom", new { matter = "Matemática", count = 1 }).ExpectJson();
        var staff = await _api.NewStaffAsync();

        await staff.Client.PutAsJsonAsync($"/Lists/{custom.Int("id")}", Body(Matters.Matemática, await NewQuestionsAsync(Matters.Matemática, 1)))
            .Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Student_cannot_edit_a_list_and_anonymous_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PutAsJsonAsync("/Lists/1", Body(Matters.Matemática, new[] { 1 })).Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().PutAsJsonAsync("/Lists/1", Body(Matters.Matemática, new[] { 1 })).Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Apagar ----------

    [Fact]
    public async Task Staff_deletes_an_official_list()
    {
        var staff = await _api.NewStaffAsync();
        var listId = await _api.CreateListAsync(Matters.Matemática, await NewQuestionsAsync(Matters.Matemática, 1));

        await staff.Client.DeleteAsync($"/Lists/{listId}").Expect(HttpStatusCode.OK);

        await staff.Client.GetAsync($"/Lists/{listId}").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Student_cannot_delete_an_official_list()
    {
        var listId = await _api.CreateListAsync(Matters.Matemática, await NewQuestionsAsync(Matters.Matemática, 1));
        var student = await _api.NewStudentAsync();

        await student.Client.DeleteAsync($"/Lists/{listId}").Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Delete_unknown_list_returns_404_and_needs_login()
    {
        var staff = await _api.NewStaffAsync();

        await staff.Client.DeleteAsync("/Lists/999999").Expect(HttpStatusCode.NotFound);
        await _api.Anonymous().DeleteAsync("/Lists/1").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Listas personalizadas ----------

    [Fact]
    public async Task Student_with_a_plan_creates_a_custom_list_and_only_he_sees_it()
    {
        await NewQuestionsAsync(Matters.Matemática, 3);
        var student = await StudentWithAccessAsync(Matters.Matemática);
        var other = await StudentWithAccessAsync(Matters.Matemática);

        var custom = await student.Client.PostAsJsonAsync("/Lists/Custom", new { title = "Meu treino", matter = "Matemática", count = 2 }).ExpectJson();
        var id = custom.Int("id");
        Assert.Equal("Meu treino", custom.Str("title"));
        Assert.Equal(2, custom.Int("questions"));

        var mine = await student.Client.GetAsync("/Lists/Mine").ExpectJson();
        Assert.True(mine.ContainsId(id));
        Assert.False((await other.Client.GetAsync("/Lists/Mine").ExpectJson()).ContainsId(id));

        // Não aparece no catálogo oficial, abre para o dono e dá 404 para os outros
        Assert.False((await student.Client.GetAsync("/Lists").ExpectJson()).ContainsId(id));
        await student.Client.GetAsync($"/Lists/{id}").Expect(HttpStatusCode.OK);
        await other.Client.GetAsync($"/Lists/{id}").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Custom_list_filters_by_topic()
    {
        var topicId = await _api.TopicIdAsync(Matters.Matemática);
        await NewQuestionsAsync(Matters.Matemática, 2);
        var student = await StudentWithAccessAsync(Matters.Matemática);

        var custom = await student.Client.PostAsJsonAsync("/Lists/Custom",
            new { matter = "Matemática", count = 2, topicIds = new[] { topicId } }).ExpectJson();

        var list = await student.Client.GetAsync($"/Lists/{custom.Int("id")}").ExpectJson();
        Assert.All(list.GetProperty("questions").Items(), q => Assert.Equal(topicId, q.Int("topicId")));
    }

    [Fact]
    public async Task Custom_list_without_a_plan_returns_403()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync("/Lists/Custom", new { matter = "Matemática", count = 1 }).Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Custom_list_rejects_invalid_data()
    {
        await NewQuestionsAsync(Matters.Matemática, 2);
        var student = await StudentWithAccessAsync(Matters.Matemática);
        var physicsTopic = await _api.TopicIdAsync(Matters.Física);

        await student.Client.PostAsJsonAsync("/Lists/Custom", new { matter = 99, count = 1 }).Expect(HttpStatusCode.BadRequest);
        await student.Client.PostAsJsonAsync("/Lists/Custom", new { matter = "Matemática", count = 0 }).Expect(HttpStatusCode.BadRequest);
        await student.Client.PostAsJsonAsync("/Lists/Custom", new { matter = "Matemática", count = 51 }).Expect(HttpStatusCode.BadRequest);
        await student.Client.PostAsJsonAsync("/Lists/Custom", new { title = new string('a', 151), matter = "Matemática", count = 1 })
            .Expect(HttpStatusCode.BadRequest);
        await student.Client.PostAsJsonAsync("/Lists/Custom", new { matter = "Matemática", count = 1, difficulties = new[] { 99 } })
            .Expect(HttpStatusCode.BadRequest);
        // Assunto de outra matéria
        await student.Client.PostAsJsonAsync("/Lists/Custom", new { matter = "Matemática", count = 1, topicIds = new[] { physicsTopic } })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Custom_list_rejects_when_there_are_not_enough_questions()
    {
        // Usa o último assunto de Matemática, que nenhum outro teste usa: terá exatamente 1 questão
        var branches = await _api.Anonymous().GetAsync($"/Topics?matter={TestData.Q(Matters.Matemática)}").ExpectJson();
        var lastTopic = branches.Items().SelectMany(b => b.GetProperty("topics").Items()).Last().Int("id");
        var admin = await _api.AdminAsync();
        await admin.PostAsJsonAsync("/Questions", new
        {
            content = TestData.Unique("Questão"), topicId = lastTopic, difficulty = "Fácil",
            alternatives = new[] { new { letter = 'A', content = "Sim", isCorrect = true }, new { letter = 'B', content = "Não", isCorrect = false } }
        }).Expect(HttpStatusCode.OK);
        var student = await StudentWithAccessAsync(Matters.Matemática);

        var error = await student.Client.PostAsJsonAsync("/Lists/Custom",
            new { matter = "Matemática", count = 2, topicIds = new[] { lastTopic } }).ExpectJson(HttpStatusCode.BadRequest);

        Assert.Equal(1, error.Int("available"));
    }

    [Fact]
    public async Task Custom_list_routes_require_login()
    {
        await _api.Anonymous().PostAsJsonAsync("/Lists/Custom", new { matter = "Matemática", count = 1 }).Expect(HttpStatusCode.Unauthorized);
        await _api.Anonymous().GetAsync("/Lists/Mine").Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Student_deletes_his_own_custom_list_but_not_someone_elses()
    {
        await NewQuestionsAsync(Matters.Matemática, 2);
        var owner = await StudentWithAccessAsync(Matters.Matemática);
        var other = await StudentWithAccessAsync(Matters.Matemática);
        var id = (await owner.Client.PostAsJsonAsync("/Lists/Custom", new { matter = "Matemática", count = 1 }).ExpectJson()).Int("id");

        await other.Client.DeleteAsync($"/Lists/{id}").Expect(HttpStatusCode.NotFound);
        await owner.Client.DeleteAsync($"/Lists/{id}").Expect(HttpStatusCode.OK);

        Assert.False((await owner.Client.GetAsync("/Lists/Mine").ExpectJson()).ContainsId(id));
    }
}
