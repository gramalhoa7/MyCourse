namespace MyCourseAPI.Tests.Tests;

// Anotações do aluno nas aulas
[Collection(ApiCollection.Name)]
public class NotesTests
{
    private readonly ApiFactory _api;
    public NotesTests(ApiFactory api) => _api = api;

    private async Task<Guid> NewLessonAsync() =>
        await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática));

    private static async Task<Guid> NoteAsync(TestUser user, Guid lessonId, string title = "Minha nota", string color = "Blue")
    {
        var json = await user.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Notes",
            new { title, description = "Detalhes", color }).ExpectJson();
        return json.GuidOf("id");
    }

    // ---------- Criar ----------

    [Fact]
    public async Task Create_note_returns_it()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();

        var note = await student.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Notes",
            new { title = "  Lembrar  ", description = "Fórmula de Bhaskara", color = "Red" }).ExpectJson();

        Assert.Equal("Lembrar", note.Str("title"));
        Assert.Equal("Red", note.Str("color"));
        Assert.Equal(lessonId, note.GuidOf("videoId"));
    }

    [Fact]
    public async Task Create_note_rejects_blank_title()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Notes", new { title = " ", color = "Blue" })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_note_rejects_title_over_100_characters()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Notes", new { title = new string('a', 101), color = "Blue" })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_note_rejects_invalid_color()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Notes", new { title = "Nota", color = 999 })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_note_on_unknown_lesson_returns_404()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync($"/Lessons/{Guid.NewGuid()}/Notes", new { title = "Nota", color = "Blue" })
            .Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_note_requires_login()
    {
        await _api.Anonymous().PostAsJsonAsync($"/Lessons/{Guid.NewGuid()}/Notes", new { title = "Nota", color = "Blue" })
            .Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Ler ----------

    [Fact]
    public async Task List_returns_only_my_notes_and_filters_by_color()
    {
        var lessonId = await NewLessonAsync();
        var mine = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        var noteId = await NoteAsync(mine, lessonId, color: "Blue");
        await NoteAsync(other, lessonId);

        var all = await mine.Client.GetAsync("/Notes").ExpectJson();
        Assert.Single(all.Items());
        Assert.True(all.ContainsId(noteId));

        var blue = await mine.Client.GetAsync("/Notes?color=Blue").ExpectJson();
        Assert.True(blue.ContainsId(noteId));

        var red = await mine.Client.GetAsync("/Notes?color=Red").ExpectJson();
        Assert.Empty(red.Items());
    }

    [Fact]
    public async Task Get_one_note_includes_the_lesson_title()
    {
        var lessonId = await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática), "Aula de frações");
        var student = await _api.NewStudentAsync();
        var noteId = await NoteAsync(student, lessonId);

        var note = await student.Client.GetAsync($"/Notes/{noteId}").ExpectJson();

        Assert.Equal("Aula de frações", note.Str("videoTitle"));
    }

    [Fact]
    public async Task Get_note_of_another_student_returns_404()
    {
        var lessonId = await NewLessonAsync();
        var owner = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        var noteId = await NoteAsync(owner, lessonId);

        await other.Client.GetAsync($"/Notes/{noteId}").Expect(HttpStatusCode.NotFound);
        await owner.Client.GetAsync($"/Notes/{Guid.NewGuid()}").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Lesson_notes_returns_only_my_notes_for_that_lesson()
    {
        var lessonA = await NewLessonAsync();
        var lessonB = await NewLessonAsync();
        var mine = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        var noteA = await NoteAsync(mine, lessonA);
        var noteB = await NoteAsync(mine, lessonB);
        var othersNote = await NoteAsync(other, lessonA);

        var notes = await mine.Client.GetAsync($"/Lessons/{lessonA}/Notes").ExpectJson();

        Assert.True(notes.ContainsId(noteA));
        Assert.False(notes.ContainsId(noteB));
        Assert.False(notes.ContainsId(othersNote));
    }

    [Fact]
    public async Task Summary_counts_notes_by_color_for_each_lesson()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();
        await NoteAsync(student, lessonId, color: "Blue");
        await NoteAsync(student, lessonId, color: "Blue");
        await NoteAsync(student, lessonId, color: "Red");

        var summary = await student.Client.GetAsync("/Notes/Summary").ExpectJson();

        var lesson = summary.ById(lessonId, "videoId");
        var colors = lesson.GetProperty("colors").Items();
        Assert.Equal(2, colors.Single(c => c.Str("color") == "Blue").Int("count"));
        Assert.Equal(1, colors.Single(c => c.Str("color") == "Red").Int("count"));
    }

    [Fact]
    public async Task Read_routes_require_login()
    {
        await _api.Anonymous().GetAsync("/Notes").Expect(HttpStatusCode.Unauthorized);
        await _api.Anonymous().GetAsync("/Notes/Summary").Expect(HttpStatusCode.Unauthorized);
        await _api.Anonymous().GetAsync($"/Notes/{Guid.NewGuid()}").Expect(HttpStatusCode.Unauthorized);
        await _api.Anonymous().GetAsync($"/Lessons/{Guid.NewGuid()}/Notes").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Editar e apagar ----------

    [Fact]
    public async Task Owner_edits_title_description_and_color()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();
        var noteId = await NoteAsync(student, lessonId, "Antes", "Blue");

        var edited = await student.Client.PutAsJsonAsync($"/Lessons/{lessonId}/Notes/{noteId}",
            new { title = "Depois", description = "Novo texto", color = "Green" }).ExpectJson();

        Assert.Equal("Depois", edited.Str("title"));
        Assert.Equal("Green", edited.Str("color"));
    }

    [Fact]
    public async Task Edit_note_of_another_student_returns_404()
    {
        var lessonId = await NewLessonAsync();
        var owner = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        var noteId = await NoteAsync(owner, lessonId);

        await other.Client.PutAsJsonAsync($"/Lessons/{lessonId}/Notes/{noteId}", new { title = "Invadi", color = "Red" })
            .Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Edit_note_rejects_invalid_data()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();
        var noteId = await NoteAsync(student, lessonId);

        await student.Client.PutAsJsonAsync($"/Lessons/{lessonId}/Notes/{noteId}", new { title = "", color = "Red" })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Owner_deletes_the_note()
    {
        var lessonId = await NewLessonAsync();
        var student = await _api.NewStudentAsync();
        var noteId = await NoteAsync(student, lessonId);

        await student.Client.DeleteAsync($"/Lessons/{lessonId}/Notes/{noteId}").Expect(HttpStatusCode.OK);

        await student.Client.GetAsync($"/Notes/{noteId}").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_note_of_another_student_returns_404()
    {
        var lessonId = await NewLessonAsync();
        var owner = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        var noteId = await NoteAsync(owner, lessonId);

        await other.Client.DeleteAsync($"/Lessons/{lessonId}/Notes/{noteId}").Expect(HttpStatusCode.NotFound);
        await owner.Client.GetAsync($"/Notes/{noteId}").Expect(HttpStatusCode.OK);   // continua lá
    }

    [Fact]
    public async Task Edit_and_delete_require_login()
    {
        var url = $"/Lessons/{Guid.NewGuid()}/Notes/{Guid.NewGuid()}";

        await _api.Anonymous().PutAsJsonAsync(url, new { title = "x", color = "Red" }).Expect(HttpStatusCode.Unauthorized);
        await _api.Anonymous().DeleteAsync(url).Expect(HttpStatusCode.Unauthorized);
    }
}
