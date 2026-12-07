namespace MyCourseAPI.Tests.Tests;

// Comentários das aulas e respostas aos comentários
[Collection(ApiCollection.Name)]
public class CommentsTests
{
    private readonly ApiFactory _api;
    public CommentsTests(ApiFactory api) => _api = api;

    private async Task<Guid> NewLessonAsync() =>
        await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática));

    private static async Task<Guid> CommentAsync(TestUser user, Guid lessonId, string content = "Ótima aula!")
    {
        var json = await user.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Comments", new { content }).ExpectJson();
        return json.GuidOf("id");
    }

    private static async Task<Guid> AnswerAsync(TestUser user, Guid lessonId, Guid commentId, string content = "Concordo")
    {
        var json = await user.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Comments/{commentId}/Answers", new { content }).ExpectJson();
        return json.GuidOf("id");
    }

    // ---------- Comentários: criar ----------

    [Fact]
    public async Task Create_comment_returns_it_with_the_author()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();

        var comment = await student.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Comments", new { content = "Gostei muito" }).ExpectJson();

        Assert.Equal("Gostei muito", comment.Str("content"));
        Assert.Equal(student.Id, comment.GuidOf("userId"));
    }

    [Fact]
    public async Task Create_comment_rejects_blank_content()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Comments", new { content = "  " }).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_comment_rejects_content_over_10000_characters()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Comments", new { content = new string('a', 10001) })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_comment_on_unknown_lesson_returns_404()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync($"/Lessons/{Guid.NewGuid()}/Comments", new { content = "Oi" }).Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_comment_requires_login()
    {
        await _api.Anonymous().PostAsJsonAsync($"/Lessons/{Guid.NewGuid()}/Comments", new { content = "Oi" })
            .Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Comentários: ler ----------

    [Fact]
    public async Task Lesson_comments_are_public()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();
        var commentId = await CommentAsync(student, lessonId);

        var comments = await _api.Anonymous().GetAsync($"/Lessons/{lessonId}/Comments").ExpectJson();

        Assert.True(comments.ContainsId(commentId));
    }

    [Fact]
    public async Task My_comments_lists_only_mine()
    {
        var lessonId = await NewLessonAsync();
        var mine = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        var commentId = await CommentAsync(mine, lessonId);

        var myList = await mine.Client.GetAsync("/Comments").ExpectJson();
        var otherList = await other.Client.GetAsync("/Comments").ExpectJson();

        Assert.True(myList.ContainsId(commentId));
        Assert.False(otherList.ContainsId(commentId));
    }

    [Fact]
    public async Task My_comments_requires_login()
    {
        await _api.Anonymous().GetAsync("/Comments").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Comentários: editar e apagar ----------

    [Fact]
    public async Task Author_edits_the_comment()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();
        var commentId = await CommentAsync(student, lessonId, "Antes");

        var edited = await student.Client.PutAsJsonAsync($"/Lessons/{lessonId}/Comments/{commentId}", new { content = "Depois" }).ExpectJson();

        Assert.Equal("Depois", edited.Str("content"));
    }

    [Fact]
    public async Task Another_student_cannot_edit_the_comment()
    {
        var lessonId = await NewLessonAsync();
        var author = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        var commentId = await CommentAsync(author, lessonId);

        await other.Client.PutAsJsonAsync($"/Lessons/{lessonId}/Comments/{commentId}", new { content = "Invadi" })
            .Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Edit_comment_rejects_blank_content_and_unknown_id()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();
        var commentId = await CommentAsync(student, lessonId);

        await student.Client.PutAsJsonAsync($"/Lessons/{lessonId}/Comments/{commentId}", new { content = "" }).Expect(HttpStatusCode.BadRequest);
        await student.Client.PutAsJsonAsync($"/Lessons/{lessonId}/Comments/{Guid.NewGuid()}", new { content = "Oi" }).Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Edit_comment_requires_login()
    {
        await _api.Anonymous().PutAsJsonAsync($"/Lessons/{Guid.NewGuid()}/Comments/{Guid.NewGuid()}", new { content = "Oi" })
            .Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Author_deletes_the_comment()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();
        var commentId = await CommentAsync(student, lessonId);

        await student.Client.DeleteAsync($"/Lessons/{lessonId}/Comments/{commentId}").Expect(HttpStatusCode.OK);

        var comments = await _api.Anonymous().GetAsync($"/Lessons/{lessonId}/Comments").ExpectJson();
        Assert.False(comments.ContainsId(commentId));
    }

    [Fact]
    public async Task Another_student_cannot_delete_the_comment()
    {
        var lessonId = await NewLessonAsync();
        var author = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        var commentId = await CommentAsync(author, lessonId);

        await other.Client.DeleteAsync($"/Lessons/{lessonId}/Comments/{commentId}").Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Delete_unknown_comment_returns_404_and_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.DeleteAsync($"/Lessons/{Guid.NewGuid()}/Comments/{Guid.NewGuid()}").Expect(HttpStatusCode.NotFound);
        await _api.Anonymous().DeleteAsync($"/Lessons/{Guid.NewGuid()}/Comments/{Guid.NewGuid()}").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Respostas aos comentários ----------

    [Fact]
    public async Task Create_answer_returns_it_with_the_author()
    {
        var lessonId = await NewLessonAsync();
        var author = await _api.NewStudentAsync();
        var replier = await _api.NewStudentAsync();
        var commentId = await CommentAsync(author, lessonId);

        var answer = await replier.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Comments/{commentId}/Answers", new { content = "Verdade!" })
            .ExpectJson();

        Assert.Equal("Verdade!", answer.Str("content"));
        Assert.Equal(replier.Id, answer.GuidOf("userId"));
    }

    [Fact]
    public async Task Create_answer_rejects_blank_content_and_content_over_10000_characters()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();
        var commentId = await CommentAsync(student, lessonId);
        var url = $"/Lessons/{lessonId}/Comments/{commentId}/Answers";

        await student.Client.PostAsJsonAsync(url, new { content = " " }).Expect(HttpStatusCode.BadRequest);
        await student.Client.PostAsJsonAsync(url, new { content = new string('a', 10001) }).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_answer_on_unknown_comment_returns_404()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Comments/{Guid.NewGuid()}/Answers", new { content = "Oi" })
            .Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_answer_requires_login()
    {
        await _api.Anonymous().PostAsJsonAsync($"/Lessons/{Guid.NewGuid()}/Comments/{Guid.NewGuid()}/Answers", new { content = "Oi" })
            .Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Answers_can_be_listed_by_both_routes_without_login()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();
        var commentId = await CommentAsync(student, lessonId);
        var answerId = await AnswerAsync(student, lessonId, commentId);

        var nested = await _api.Anonymous().GetAsync($"/Lessons/{lessonId}/Comments/{commentId}/Answers").ExpectJson();
        var direct = await _api.Anonymous().GetAsync($"/Comments/{commentId}/Answers").ExpectJson();

        Assert.True(nested.ContainsId(answerId));
        Assert.True(direct.ContainsId(answerId));
    }

    [Fact]
    public async Task Author_edits_and_deletes_the_answer()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();
        var commentId = await CommentAsync(student, lessonId);
        var answerId = await AnswerAsync(student, lessonId, commentId, "Antes");
        var url = $"/Lessons/{lessonId}/Comments/{commentId}/Answers/{answerId}";

        var edited = await student.Client.PutAsJsonAsync(url, new { content = "Depois" }).ExpectJson();
        Assert.Equal("Depois", edited.Str("content"));

        await student.Client.DeleteAsync(url).Expect(HttpStatusCode.OK);

        var answers = await _api.Anonymous().GetAsync($"/Comments/{commentId}/Answers").ExpectJson();
        Assert.False(answers.ContainsId(answerId));
    }

    [Fact]
    public async Task Another_student_cannot_edit_or_delete_the_answer()
    {
        var lessonId = await NewLessonAsync();
        var author = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        var commentId = await CommentAsync(author, lessonId);
        var answerId = await AnswerAsync(author, lessonId, commentId);
        var url = $"/Lessons/{lessonId}/Comments/{commentId}/Answers/{answerId}";

        await other.Client.PutAsJsonAsync(url, new { content = "Invadi" }).Expect(HttpStatusCode.Forbidden);
        await other.Client.DeleteAsync(url).Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Edit_answer_rejects_blank_content_and_unknown_id()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();
        var commentId = await CommentAsync(student, lessonId);
        var answerId = await AnswerAsync(student, lessonId, commentId);

        await student.Client.PutAsJsonAsync($"/Lessons/{lessonId}/Comments/{commentId}/Answers/{answerId}", new { content = "" })
            .Expect(HttpStatusCode.BadRequest);
        await student.Client.PutAsJsonAsync($"/Lessons/{lessonId}/Comments/{commentId}/Answers/{Guid.NewGuid()}", new { content = "Oi" })
            .Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_unknown_answer_returns_404_and_answer_routes_need_login()
    {
        var student = await _api.NewStudentAsync();
        var url = $"/Lessons/{Guid.NewGuid()}/Comments/{Guid.NewGuid()}/Answers/{Guid.NewGuid()}";

        await student.Client.DeleteAsync(url).Expect(HttpStatusCode.NotFound);
        await _api.Anonymous().DeleteAsync(url).Expect(HttpStatusCode.Unauthorized);
        await _api.Anonymous().PutAsJsonAsync(url, new { content = "Oi" }).Expect(HttpStatusCode.Unauthorized);
    }
}
