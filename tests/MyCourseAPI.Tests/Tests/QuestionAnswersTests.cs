namespace MyCourseAPI.Tests.Tests;

// O aluno responde questões e vê o histórico
[Collection(ApiCollection.Name)]
public class QuestionAnswersTests
{
    private readonly ApiFactory _api;
    public QuestionAnswersTests(ApiFactory api) => _api = api;

    private async Task<(int QuestionId, TestUser Student)> SetupAsync(Matters matter = Matters.Matemática, char correct = 'B')
    {
        var questionId = await _api.CreateQuestionAsync(await _api.TopicIdAsync(matter), correct);
        var student = await _api.NewStudentAsync();
        await _api.GrantAccessAsync(student, matter);
        return (questionId, student);
    }

    // ---------- Responder ----------

    [Fact]
    public async Task Correct_answer_is_graded_by_the_server()
    {
        var (questionId, student) = await SetupAsync(correct: 'B');

        var result = await student.Client.PostAsJsonAsync($"/Questions/{questionId}/Answers", new { letter = "B" }).ExpectJson();

        Assert.True(result.Bool("isCorrect"));
        Assert.Equal("B", result.Str("correctLetter"));
        Assert.Equal(1, result.Int("attempt"));
    }

    [Fact]
    public async Task Wrong_answer_shows_the_correct_letter_and_counts_attempts()
    {
        var (questionId, student) = await SetupAsync(correct: 'B');

        await student.Client.PostAsJsonAsync($"/Questions/{questionId}/Answers", new { letter = "A" }).Expect(HttpStatusCode.OK);
        var second = await student.Client.PostAsJsonAsync($"/Questions/{questionId}/Answers", new { letter = "C" }).ExpectJson();

        Assert.False(second.Bool("isCorrect"));
        Assert.Equal("B", second.Str("correctLetter"));
        Assert.Equal(2, second.Int("attempt"));
    }

    [Fact]
    public async Task Lowercase_letter_is_accepted()
    {
        var (questionId, student) = await SetupAsync(correct: 'B');

        var result = await student.Client.PostAsJsonAsync($"/Questions/{questionId}/Answers", new { letter = "b" }).ExpectJson();

        Assert.True(result.Bool("isCorrect"));
    }

    [Fact]
    public async Task Answer_without_a_plan_returns_403()
    {
        var questionId = await _api.CreateQuestionAsync(await _api.TopicIdAsync(Matters.Matemática));
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync($"/Questions/{questionId}/Answers", new { letter = "A" }).Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Answer_with_a_plan_for_another_matter_returns_403()
    {
        var questionId = await _api.CreateQuestionAsync(await _api.TopicIdAsync(Matters.Matemática));
        var student = await _api.NewStudentAsync();
        await _api.GrantAccessAsync(student, Matters.Física);

        await student.Client.PostAsJsonAsync($"/Questions/{questionId}/Answers", new { letter = "A" }).Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Answer_with_an_invalid_letter_returns_400()
    {
        var (questionId, student) = await SetupAsync();

        await student.Client.PostAsJsonAsync($"/Questions/{questionId}/Answers", new { letter = "1" }).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Answer_with_a_letter_the_question_does_not_have_returns_400()
    {
        var (questionId, student) = await SetupAsync();   // só tem A, B e C

        await student.Client.PostAsJsonAsync($"/Questions/{questionId}/Answers", new { letter = "Z" }).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Written_question_cannot_be_graded_automatically()
    {
        var questionId = await _api.CreateQuestionAsync(await _api.TopicIdAsync(Matters.Matemática), written: true);
        var student = await _api.NewStudentAsync();
        await _api.GrantAccessAsync(student, Matters.Matemática);

        await student.Client.PostAsJsonAsync($"/Questions/{questionId}/Answers", new { letter = "A" }).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Answer_unknown_question_returns_404()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync("/Questions/999999/Answers", new { letter = "A" }).Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Answer_requires_login()
    {
        await _api.Anonymous().PostAsJsonAsync("/Questions/1/Answers", new { letter = "A" }).Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Minhas tentativas numa questão ----------

    [Fact]
    public async Task Attempts_of_a_question_list_only_my_answers()
    {
        var (questionId, student) = await SetupAsync();
        var other = await _api.NewStudentAsync();
        await _api.GrantAccessAsync(other, Matters.Matemática);
        await student.Client.PostAsJsonAsync($"/Questions/{questionId}/Answers", new { letter = "A" }).Expect(HttpStatusCode.OK);
        await student.Client.PostAsJsonAsync($"/Questions/{questionId}/Answers", new { letter = "B" }).Expect(HttpStatusCode.OK);
        await other.Client.PostAsJsonAsync($"/Questions/{questionId}/Answers", new { letter = "C" }).Expect(HttpStatusCode.OK);

        var mine = await student.Client.GetAsync($"/Questions/{questionId}/Answers").ExpectJson();
        var theirs = await other.Client.GetAsync($"/Questions/{questionId}/Answers").ExpectJson();

        Assert.Equal(2, mine.Items().Count);
        Assert.Single(theirs.Items());
    }

    [Fact]
    public async Task Attempts_of_unknown_question_returns_404_and_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync("/Questions/999999/Answers").Expect(HttpStatusCode.NotFound);
        await _api.Anonymous().GetAsync("/Questions/1/Answers").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Histórico geral ----------

    [Fact]
    public async Task History_counts_total_and_correct_answers_with_paging()
    {
        var (questionId, student) = await SetupAsync(correct: 'B');
        await student.Client.PostAsJsonAsync($"/Questions/{questionId}/Answers", new { letter = "A" }).Expect(HttpStatusCode.OK);
        await student.Client.PostAsJsonAsync($"/Questions/{questionId}/Answers", new { letter = "B" }).Expect(HttpStatusCode.OK);

        var history = await student.Client.GetAsync("/Questions/Answers/Mine").ExpectJson();
        Assert.Equal(2, history.Int("total"));
        Assert.Equal(1, history.Int("correct"));
        Assert.Equal(2, history.GetProperty("items").Items().Count);

        var paged = await student.Client.GetAsync("/Questions/Answers/Mine?pageSize=1").ExpectJson();
        Assert.Single(paged.GetProperty("items").Items());
        Assert.Equal(2, paged.Int("total"));
    }

    [Fact]
    public async Task History_filters_by_matter()
    {
        var (questionId, student) = await SetupAsync(Matters.Matemática);
        await student.Client.PostAsJsonAsync($"/Questions/{questionId}/Answers", new { letter = "B" }).Expect(HttpStatusCode.OK);

        var math = await student.Client.GetAsync($"/Questions/Answers/Mine?matter={TestData.Q(Matters.Matemática)}").ExpectJson();
        var physics = await student.Client.GetAsync($"/Questions/Answers/Mine?matter={TestData.Q(Matters.Física)}").ExpectJson();

        Assert.Equal(1, math.Int("total"));
        Assert.Equal(0, physics.Int("total"));
    }

    [Fact]
    public async Task History_of_a_new_student_is_empty_and_needs_login()
    {
        var student = await _api.NewStudentAsync();

        var history = await student.Client.GetAsync("/Questions/Answers/Mine").ExpectJson();
        Assert.Equal(0, history.Int("total"));

        await _api.Anonymous().GetAsync("/Questions/Answers/Mine").Expect(HttpStatusCode.Unauthorized);
    }
}
