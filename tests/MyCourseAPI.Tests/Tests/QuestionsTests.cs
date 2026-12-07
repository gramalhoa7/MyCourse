namespace MyCourseAPI.Tests.Tests;

// Banco de questões (equipe) e a rota pública de assuntos (Topics)
[Collection(ApiCollection.Name)]
public class QuestionsTests
{
    private readonly ApiFactory _api;
    public QuestionsTests(ApiFactory api) => _api = api;

    private static object Alt(char letter, bool correct, string? content = null) =>
        new { letter, content = content ?? $"Alternativa {letter}", isCorrect = correct };

    private static object Body(int topicId, object[]? alternatives = null, string? content = null, string difficulty = "Fácil",
        string? imageUrl = null, string? resolutionVideoUrl = null) => new
    {
        content = content ?? TestData.Unique("Questão"),
        imageUrl,
        topicId,
        difficulty,
        resolutionText = "Resolução",
        resolutionVideoUrl,
        alternatives = alternatives ?? new[] { Alt('A', false), Alt('B', true), Alt('C', false) }
    };

    // ---------- Topics (público) ----------

    [Fact]
    public async Task Topics_is_public_and_lists_areas_of_both_matters()
    {
        var branches = await _api.Anonymous().GetAsync("/Topics").ExpectJson();

        var matters = branches.Items().Select(b => b.Str("matter")).Distinct().ToList();
        Assert.Contains("Matemática", matters);
        Assert.Contains("Física", matters);
    }

    [Theory]
    [InlineData("matter")]
    [InlineData("mat")]
    public async Task Topics_filters_by_matter_with_either_parameter_name(string parameter)
    {
        var branches = await _api.Anonymous().GetAsync($"/Topics?{parameter}={TestData.Q(Matters.Física)}").ExpectJson();

        Assert.NotEmpty(branches.Items());
        Assert.All(branches.Items(), b => Assert.Equal("Física", b.Str("matter")));
    }

    // ---------- Criar ----------

    [Fact]
    public async Task Staff_creates_a_question_with_alternatives()
    {
        var staff = await _api.NewStaffAsync();
        var topicId = await _api.TopicIdAsync(Matters.Matemática);

        var created = await staff.Client.PostAsJsonAsync("/Questions", Body(topicId)).ExpectJson();

        var question = await staff.Client.GetAsync($"/Questions/{created.Int("id")}").ExpectJson();
        var alternatives = question.GetProperty("alternatives").Items();
        Assert.Equal(new[] { "A", "B", "C" }, alternatives.Select(a => a.Str("letter")).ToArray());
        Assert.Equal(1, alternatives.Count(a => a.Bool("isCorrect")));
    }

    [Fact]
    public async Task A_written_question_has_no_alternatives()
    {
        var staff = await _api.NewStaffAsync();
        var topicId = await _api.TopicIdAsync(Matters.Física);

        var created = await staff.Client.PostAsJsonAsync("/Questions", Body(topicId, alternatives: Array.Empty<object>())).ExpectJson();

        var question = await staff.Client.GetAsync($"/Questions/{created.Int("id")}").ExpectJson();
        Assert.Empty(question.GetProperty("alternatives").Items());
    }

    [Fact]
    public async Task Create_question_accepts_an_image_instead_of_text()
    {
        var staff = await _api.NewStaffAsync();
        var topicId = await _api.TopicIdAsync(Matters.Matemática);

        await staff.Client.PostAsJsonAsync("/Questions", new
        {
            content = "", imageUrl = "https://exemplo.com/q.png", topicId, difficulty = "Fácil",
            alternatives = new[] { Alt('A', true), Alt('B', false) }
        }).Expect(HttpStatusCode.OK);
    }

    public static IEnumerable<object[]> InvalidQuestions()
    {
        var a = (char l, bool c) => new { letter = l, content = $"Alt {l}", isCorrect = c };

        yield return new object[] { "sem texto nem imagem", new { content = "", topicId = 1, difficulty = "Fácil", alternatives = new[] { a('A', true), a('B', false) } } };
        yield return new object[] { "assunto inexistente", new { content = "Q", topicId = 999999, difficulty = "Fácil", alternatives = new[] { a('A', true), a('B', false) } } };
        yield return new object[] { "dificuldade inválida", new { content = "Q", topicId = 1, difficulty = 99, alternatives = new[] { a('A', true), a('B', false) } } };
        yield return new object[] { "só uma alternativa", new { content = "Q", topicId = 1, difficulty = "Fácil", alternatives = new[] { a('A', true) } } };
        yield return new object[] { "letras repetidas", new { content = "Q", topicId = 1, difficulty = "Fácil", alternatives = new[] { a('A', true), a('A', false) } } };
        yield return new object[] { "nenhuma correta", new { content = "Q", topicId = 1, difficulty = "Fácil", alternatives = new[] { a('A', false), a('B', false) } } };
        yield return new object[] { "duas corretas", new { content = "Q", topicId = 1, difficulty = "Fácil", alternatives = new[] { a('A', true), a('B', true) } } };
        yield return new object[] { "letra fora de A-Z", new { content = "Q", topicId = 1, difficulty = "Fácil", alternatives = new[] { a('1', true), a('B', false) } } };
        yield return new object[] { "link de vídeo inválido", new { content = "Q", topicId = 1, difficulty = "Fácil", resolutionVideoUrl = "javascript:alert(1)", alternatives = new[] { a('A', true), a('B', false) } } };
    }

    [Theory]
    [MemberData(nameof(InvalidQuestions))]
    public async Task Create_question_rejects_invalid_data(string reason, object body)
    {
        var staff = await _api.NewStaffAsync();

        await staff.Client.PostAsJsonAsync("/Questions", body).Expect(HttpStatusCode.BadRequest);
        _ = reason;   // só aparece no nome do teste, para saber qual caso falhou
    }

    [Fact]
    public async Task Create_question_rejects_more_than_the_maximum_number_of_alternatives()
    {
        var staff = await _api.NewStaffAsync();
        var topicId = await _api.TopicIdAsync(Matters.Matemática);
        var many = "ABCDEFGHIJK".Select((l, i) => Alt(l, i == 0)).ToArray();   // 11 alternativas

        await staff.Client.PostAsJsonAsync("/Questions", Body(topicId, many)).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Student_cannot_create_a_question_and_anonymous_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync("/Questions", Body(1)).Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().PostAsJsonAsync("/Questions", Body(1)).Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Ler ----------

    [Fact]
    public async Task Question_bank_lists_with_filters_and_paging()
    {
        var staff = await _api.NewStaffAsync();
        var topicId = await _api.TopicIdAsync(Matters.Física);
        var first = await _api.CreateQuestionAsync(topicId);
        await _api.CreateQuestionAsync(topicId);

        var byTopic = await staff.Client.GetAsync($"/Questions?topicId={topicId}").ExpectJson();
        Assert.True(byTopic.Int("total") >= 2);
        Assert.True(byTopic.GetProperty("items").ContainsId(first));
        Assert.All(byTopic.GetProperty("items").Items(), q => Assert.Equal("Física", q.Str("matter")));

        var paged = await staff.Client.GetAsync($"/Questions?topicId={topicId}&pageSize=1").ExpectJson();
        Assert.Single(paged.GetProperty("items").Items());
        Assert.Equal(1, paged.Int("pageSize"));
    }

    [Fact]
    public async Task Question_bank_filters_by_difficulty()
    {
        var staff = await _api.NewStaffAsync();
        var topicId = await _api.TopicIdAsync(Matters.Matemática);
        await staff.Client.PostAsJsonAsync("/Questions", Body(topicId, difficulty: "Fácil")).Expect(HttpStatusCode.OK);

        var easy = await staff.Client.GetAsync($"/Questions?difficulty={Uri.EscapeDataString("Fácil")}").ExpectJson();

        Assert.NotEmpty(easy.GetProperty("items").Items());
        Assert.All(easy.GetProperty("items").Items(), q => Assert.Equal("Fácil", q.Str("difficulty")));
    }

    [Fact]
    public async Task Question_bank_is_forbidden_for_students_and_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync("/Questions").Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().GetAsync("/Questions").Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_one_question_shows_the_answer_key_to_staff_only()
    {
        var staff = await _api.NewStaffAsync();
        var student = await _api.NewStudentAsync();
        var id = await _api.CreateQuestionAsync(await _api.TopicIdAsync(Matters.Matemática), correct: 'C');

        var question = await staff.Client.GetAsync($"/Questions/{id}").ExpectJson();
        var correct = question.GetProperty("alternatives").Items().Single(a => a.Bool("isCorrect"));
        Assert.Equal("C", correct.Str("letter"));

        await student.Client.GetAsync($"/Questions/{id}").Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().GetAsync($"/Questions/{id}").Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_unknown_question_returns_404()
    {
        var staff = await _api.NewStaffAsync();

        await staff.Client.GetAsync("/Questions/999999").Expect(HttpStatusCode.NotFound);
    }

    // ---------- Resolução ----------

    [Fact]
    public async Task Resolution_requires_a_plan_for_the_matter()
    {
        var id = await _api.CreateQuestionAsync(await _api.TopicIdAsync(Matters.Matemática), correct: 'B');
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync($"/Questions/{id}/Resolution").Expect(HttpStatusCode.Forbidden);

        await _api.GrantAccessAsync(student, Matters.Matemática);
        var resolution = await student.Client.GetAsync($"/Questions/{id}/Resolution").ExpectJson();

        Assert.Equal("B", resolution.Str("correctLetter"));
        Assert.Equal("Resolução em texto", resolution.Str("resolutionText"));
        Assert.Equal("https://exemplo.com/resolucao", resolution.Str("resolutionVideoUrl"));
    }

    [Fact]
    public async Task Resolution_is_always_open_for_staff()
    {
        var id = await _api.CreateQuestionAsync(await _api.TopicIdAsync(Matters.Física));
        var staff = await _api.NewStaffAsync();

        await staff.Client.GetAsync($"/Questions/{id}/Resolution").Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Resolution_of_unknown_question_returns_404_and_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync("/Questions/999999/Resolution").Expect(HttpStatusCode.NotFound);
        await _api.Anonymous().GetAsync("/Questions/1/Resolution").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Editar ----------

    [Fact]
    public async Task Edit_question_keeps_the_ids_of_letters_that_stay_and_replaces_the_rest()
    {
        var staff = await _api.NewStaffAsync();
        var topicId = await _api.TopicIdAsync(Matters.Matemática);
        var id = await _api.CreateQuestionAsync(topicId);
        var before = await staff.Client.GetAsync($"/Questions/{id}").ExpectJson();
        var idOfA = before.GetProperty("alternatives").Items().Single(a => a.Str("letter") == "A").Int("id");

        // A e B ficam, C sai, D entra
        await staff.Client.PutAsJsonAsync($"/Questions/{id}", Body(topicId, new[] { Alt('A', false, "A nova"), Alt('B', true), Alt('D', false) }))
            .Expect(HttpStatusCode.OK);

        var after = await staff.Client.GetAsync($"/Questions/{id}").ExpectJson();
        var alternatives = after.GetProperty("alternatives").Items();
        Assert.Equal(new[] { "A", "B", "D" }, alternatives.Select(a => a.Str("letter")).ToArray());

        var a2 = alternatives.Single(a => a.Str("letter") == "A");
        Assert.Equal(idOfA, a2.Int("id"));
        Assert.Equal("A nova", a2.Str("content"));
    }

    [Fact]
    public async Task Edit_question_rejects_invalid_data()
    {
        var staff = await _api.NewStaffAsync();
        var topicId = await _api.TopicIdAsync(Matters.Matemática);
        var id = await _api.CreateQuestionAsync(topicId);

        await staff.Client.PutAsJsonAsync($"/Questions/{id}", Body(topicId, new[] { Alt('A', true) })).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Edit_unknown_question_returns_404()
    {
        var staff = await _api.NewStaffAsync();

        await staff.Client.PutAsJsonAsync("/Questions/999999", Body(1)).Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Student_cannot_edit_a_question_and_anonymous_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PutAsJsonAsync("/Questions/1", Body(1)).Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().PutAsJsonAsync("/Questions/1", Body(1)).Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Apagar ----------

    [Fact]
    public async Task Staff_deletes_an_unused_question()
    {
        var staff = await _api.NewStaffAsync();
        var id = await _api.CreateQuestionAsync(await _api.TopicIdAsync(Matters.Matemática));

        await staff.Client.DeleteAsync($"/Questions/{id}").Expect(HttpStatusCode.OK);

        await staff.Client.GetAsync($"/Questions/{id}").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cannot_delete_a_question_that_is_in_a_list()
    {
        var staff = await _api.NewStaffAsync();
        var id = await _api.CreateQuestionAsync(await _api.TopicIdAsync(Matters.Matemática));
        await _api.CreateListAsync(Matters.Matemática, new[] { id });

        await staff.Client.DeleteAsync($"/Questions/{id}").Expect(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Delete_unknown_question_returns_404()
    {
        var staff = await _api.NewStaffAsync();

        await staff.Client.DeleteAsync("/Questions/999999").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Student_cannot_delete_a_question_and_anonymous_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.DeleteAsync("/Questions/1").Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().DeleteAsync("/Questions/1").Expect(HttpStatusCode.Unauthorized);
    }
}
