namespace MyCourseAPI.Tests.Tests;

// Respostas da equipe aos chamados
[Collection(ApiCollection.Name)]
public class SupportAnswersTests
{
    private readonly ApiFactory _api;
    public SupportAnswersTests(ApiFactory api) => _api = api;

    private async Task<(TestUser Student, Guid SupportId)> NewSupportTicketAsync()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var student = await _api.NewStudentAsync();
        var json = await student.Client.PostAsJsonAsync("/Supports", new { subjectId, text = "Preciso de ajuda" })
            .ExpectJson(HttpStatusCode.Created);
        return (student, json.GuidOf("id"));
    }

    private static async Task<Guid> AnswerAsync(TestUser team, Guid supportId, string text = "Vamos resolver")
    {
        var json = await team.Client.PostAsJsonAsync($"/Supports/{supportId}/Answers", new { text })
            .ExpectJson(HttpStatusCode.Created);
        return json.GuidOf("id");
    }

    // ---------- Responder ----------

    [Fact]
    public async Task Support_team_answers_and_the_ticket_is_marked_as_responded()
    {
        var (student, supportId) = await NewSupportTicketAsync();
        var support = await _api.NewSupportAsync();

        var answer = await support.Client.PostAsJsonAsync($"/Supports/{supportId}/Answers", new { text = "Já resolvemos" })
            .ExpectJson(HttpStatusCode.Created);

        Assert.Equal("Já resolvemos", answer.Str("text"));
        Assert.Equal(support.Id, answer.GuidOf("userId"));

        var ticket = await student.Client.GetAsync($"/Supports/{supportId}").ExpectJson();
        Assert.Equal("Responded", ticket.Str("status"));
    }

    [Fact]
    public async Task Student_cannot_answer_a_ticket()
    {
        var (student, supportId) = await NewSupportTicketAsync();

        await student.Client.PostAsJsonAsync($"/Supports/{supportId}/Answers", new { text = "Eu mesmo" })
            .Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Answer_rejects_blank_text()
    {
        var (_, supportId) = await NewSupportTicketAsync();
        var support = await _api.NewSupportAsync();

        await support.Client.PostAsJsonAsync($"/Supports/{supportId}/Answers", new { text = " " })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Answer_rejects_text_over_10000_characters()
    {
        var (_, supportId) = await NewSupportTicketAsync();
        var support = await _api.NewSupportAsync();

        await support.Client.PostAsJsonAsync($"/Supports/{supportId}/Answers", new { text = new string('a', 10001) })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Answer_unknown_ticket_returns_404()
    {
        var support = await _api.NewSupportAsync();

        await support.Client.PostAsJsonAsync($"/Supports/{Guid.NewGuid()}/Answers", new { text = "Oi" })
            .Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Answer_requires_login()
    {
        await _api.Anonymous().PostAsJsonAsync($"/Supports/{Guid.NewGuid()}/Answers", new { text = "Oi" })
            .Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Listar ----------

    [Fact]
    public async Task Owner_and_support_team_can_list_the_answers()
    {
        var (student, supportId) = await NewSupportTicketAsync();
        var support = await _api.NewSupportAsync();
        var answerId = await AnswerAsync(support, supportId);

        var asOwner = await student.Client.GetAsync($"/Supports/{supportId}/Answers").ExpectJson();
        var asTeam = await support.Client.GetAsync($"/Supports/{supportId}/Answers").ExpectJson();

        Assert.True(asOwner.ContainsId(answerId));
        Assert.True(asTeam.ContainsId(answerId));
    }

    [Fact]
    public async Task Another_student_cannot_list_the_answers()
    {
        var (_, supportId) = await NewSupportTicketAsync();
        var other = await _api.NewStudentAsync();

        await other.Client.GetAsync($"/Supports/{supportId}/Answers").Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task List_answers_of_unknown_ticket_returns_404()
    {
        var support = await _api.NewSupportAsync();

        await support.Client.GetAsync($"/Supports/{Guid.NewGuid()}/Answers").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task List_answers_requires_login()
    {
        await _api.Anonymous().GetAsync($"/Supports/{Guid.NewGuid()}/Answers").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Editar ----------

    [Fact]
    public async Task Author_can_edit_the_answer()
    {
        var (_, supportId) = await NewSupportTicketAsync();
        var support = await _api.NewSupportAsync();
        var answerId = await AnswerAsync(support, supportId, "Texto antigo");

        var edited = await support.Client.PutAsJsonAsync($"/Supports/{supportId}/Answers/{answerId}", new { text = "Texto novo" })
            .ExpectJson();

        Assert.Equal("Texto novo", edited.Str("text"));
    }

    [Fact]
    public async Task Another_team_member_cannot_edit_the_answer()
    {
        var (_, supportId) = await NewSupportTicketAsync();
        var author = await _api.NewSupportAsync();
        var colleague = await _api.NewSupportAsync();
        var answerId = await AnswerAsync(author, supportId);

        await colleague.Client.PutAsJsonAsync($"/Supports/{supportId}/Answers/{answerId}", new { text = "Mudei" })
            .Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Student_cannot_edit_an_answer()
    {
        var (student, supportId) = await NewSupportTicketAsync();
        var support = await _api.NewSupportAsync();
        var answerId = await AnswerAsync(support, supportId);

        await student.Client.PutAsJsonAsync($"/Supports/{supportId}/Answers/{answerId}", new { text = "Mudei" })
            .Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Edit_unknown_answer_returns_404()
    {
        var (_, supportId) = await NewSupportTicketAsync();
        var support = await _api.NewSupportAsync();

        await support.Client.PutAsJsonAsync($"/Supports/{supportId}/Answers/{Guid.NewGuid()}", new { text = "Oi" })
            .Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Edit_answer_rejects_blank_text()
    {
        var (_, supportId) = await NewSupportTicketAsync();
        var support = await _api.NewSupportAsync();
        var answerId = await AnswerAsync(support, supportId);

        await support.Client.PutAsJsonAsync($"/Supports/{supportId}/Answers/{answerId}", new { text = "" })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Edit_answer_requires_login()
    {
        await _api.Anonymous().PutAsJsonAsync($"/Supports/{Guid.NewGuid()}/Answers/{Guid.NewGuid()}", new { text = "Oi" })
            .Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Apagar ----------

    [Fact]
    public async Task Author_can_delete_the_answer()
    {
        var (student, supportId) = await NewSupportTicketAsync();
        var support = await _api.NewSupportAsync();
        var answerId = await AnswerAsync(support, supportId);

        await support.Client.DeleteAsync($"/Supports/{supportId}/Answers/{answerId}").Expect(HttpStatusCode.OK);

        var answers = await student.Client.GetAsync($"/Supports/{supportId}/Answers").ExpectJson();
        Assert.False(answers.ContainsId(answerId));
    }

    [Fact]
    public async Task Another_team_member_cannot_delete_the_answer()
    {
        var (_, supportId) = await NewSupportTicketAsync();
        var author = await _api.NewSupportAsync();
        var colleague = await _api.NewSupportAsync();
        var answerId = await AnswerAsync(author, supportId);

        await colleague.Client.DeleteAsync($"/Supports/{supportId}/Answers/{answerId}").Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Student_cannot_delete_an_answer()
    {
        var (student, supportId) = await NewSupportTicketAsync();
        var support = await _api.NewSupportAsync();
        var answerId = await AnswerAsync(support, supportId);

        await student.Client.DeleteAsync($"/Supports/{supportId}/Answers/{answerId}").Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Delete_unknown_answer_returns_404()
    {
        var (_, supportId) = await NewSupportTicketAsync();
        var support = await _api.NewSupportAsync();

        await support.Client.DeleteAsync($"/Supports/{supportId}/Answers/{Guid.NewGuid()}").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_answer_requires_login()
    {
        await _api.Anonymous().DeleteAsync($"/Supports/{Guid.NewGuid()}/Answers/{Guid.NewGuid()}")
            .Expect(HttpStatusCode.Unauthorized);
    }
}
