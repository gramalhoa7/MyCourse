namespace MyCourseAPI.Tests.Tests;

// Paginação das listas: { total, page, pageSize, items }
[Collection(ApiCollection.Name)]
public class PagingTests
{
    private readonly ApiFactory _api;
    public PagingTests(ApiFactory api) => _api = api;

    // Pede uma página e confere o formato da resposta
    private static async Task<JsonElement> PageAsync(HttpClient client, string url, int page, int pageSize)
    {
        var separator = url.Contains('?') ? '&' : '?';
        var json = await client.GetAsync($"{url}{separator}page={page}&pageSize={pageSize}").ExpectJson();

        Assert.Equal(page, json.Int("page"));
        Assert.Equal(pageSize, json.Int("pageSize"));
        Assert.True(json.Int("total") >= json.GetProperty("items").Items().Count);
        return json;
    }

    // Anda página por página e devolve os Ids na ordem em que vieram
    private static async Task<List<string>> CollectIdsAsync(HttpClient client, string url, int pageSize)
    {
        var ids = new List<string>();
        for (var page = 1; ; page++)
        {
            var json = await PageAsync(client, url, page, pageSize);
            var items = json.GetProperty("items").Items();
            if (items.Count == 0) break;
            ids.AddRange(items.Select(i => i.GetProperty("id").ToString()));
            if (ids.Count >= json.Int("total")) break;
        }
        return ids;
    }

    // Pausa curta para os itens não nascerem no mesmo instante (a ordem é por data de criação)
    private static Task Tick() => Task.Delay(30);

    // ---------- Regras gerais (valem para todas as listas) ----------

    [Fact]
    public async Task Without_parameters_the_first_page_has_20_items_at_most()
    {
        var support = await _api.NewSupportAsync();

        var json = await support.Client.GetAsync("/Supports/All").ExpectJson();

        Assert.Equal(1, json.Int("page"));
        Assert.Equal(20, json.Int("pageSize"));
        Assert.True(json.GetProperty("items").Items().Count <= 20);
    }

    [Theory]
    [InlineData("pageSize=1000", 1, 100)]   // máximo de 100 por página
    [InlineData("pageSize=0", 1, 1)]
    [InlineData("pageSize=-5", 1, 1)]
    [InlineData("page=0", 1, 20)]
    [InlineData("page=-3", 1, 20)]
    public async Task Out_of_range_values_are_corrected_instead_of_failing(string query, int expectedPage, int expectedPageSize)
    {
        var support = await _api.NewSupportAsync();

        var json = await support.Client.GetAsync($"/Supports/All?{query}").ExpectJson();

        Assert.Equal(expectedPage, json.Int("page"));
        Assert.Equal(expectedPageSize, json.Int("pageSize"));
    }

    [Fact]
    public async Task A_page_past_the_end_is_empty_but_keeps_the_total()
    {
        var student = await _api.NewStudentAsync();
        var lessonId = await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática));
        await student.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Notes", new { title = "Nota", color = "Blue" }).Expect(HttpStatusCode.OK);

        var json = await PageAsync(student.Client, "/Notes", page: 999, pageSize: 10);

        Assert.Empty(json.GetProperty("items").Items());
        Assert.Equal(1, json.Int("total"));
    }

    [Fact]
    public async Task Text_instead_of_a_number_returns_400()
    {
        var support = await _api.NewSupportAsync();

        await support.Client.GetAsync("/Supports/All?page=abc").Expect(HttpStatusCode.BadRequest);
    }

    // ---------- Chamados ----------

    [Fact]
    public async Task My_supports_are_paged_newest_first_without_repeating_items()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var student = await _api.NewStudentAsync();
        var created = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var support = await student.Client.PostAsJsonAsync("/Supports", new { subjectId, text = $"Chamado {i}" })
                .ExpectJson(HttpStatusCode.Created);
            created.Add(support.Str("id"));
            await Tick();
        }

        var first = await PageAsync(student.Client, "/Supports", 1, 2);
        Assert.Equal(3, first.Int("total"));
        Assert.Equal(2, first.GetProperty("items").Items().Count);
        Assert.Single((await PageAsync(student.Client, "/Supports", 2, 2)).GetProperty("items").Items());

        var ids = await CollectIdsAsync(student.Client, "/Supports", 1);
        created.Reverse();   // mais recente primeiro
        Assert.Equal(created, ids);
    }

    [Fact]
    public async Task A_deleted_support_leaves_my_list()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var student = await _api.NewStudentAsync();
        var keep = (await student.Client.PostAsJsonAsync("/Supports", new { subjectId, text = "Fica" }).ExpectJson(HttpStatusCode.Created)).Str("id");
        var gone = (await student.Client.PostAsJsonAsync("/Supports", new { subjectId, text = "Some" }).ExpectJson(HttpStatusCode.Created)).Str("id");

        await student.Client.DeleteAsync($"/Supports/{gone}").Expect(HttpStatusCode.OK);

        var list = await student.Client.GetAsync("/Supports").ExpectJson();
        Assert.Equal(1, list.Int("total"));
        Assert.True(list.GetProperty("items").ContainsId(keep));
    }

    [Fact]
    public async Task The_support_team_inbox_is_paged()
    {
        var subjectId = await _api.CreateSubjectAsync();
        var support = await _api.NewSupportAsync();
        for (var i = 0; i < 3; i++)
        {
            var student = await _api.NewStudentAsync();
            await student.Client.PostAsJsonAsync("/Supports", new { subjectId, text = $"Chamado {i}" }).Expect(HttpStatusCode.Created);
        }

        var first = await PageAsync(support.Client, "/Supports/All", 1, 2);
        var second = await PageAsync(support.Client, "/Supports/All", 2, 2);

        Assert.True(first.Int("total") >= 3);
        Assert.Equal(2, first.GetProperty("items").Items().Count);
        var firstIds = first.GetProperty("items").Items().Select(i => i.Str("id")).ToHashSet();
        Assert.DoesNotContain(second.GetProperty("items").Items(), i => firstIds.Contains(i.Str("id")));
    }

    // ---------- Contratos (equipe) ----------

    [Fact]
    public async Task The_contracts_list_is_paged_and_still_filters_by_status()
    {
        var staff = await _api.NewStaffAsync();
        for (var i = 0; i < 3; i++)
        {
            var planId = await _api.CreatePlanAsync(10m, 3, Matters.Matemática);
            var student = await _api.NewStudentAsync();
            await student.Client.PostAsJsonAsync("/Contracts", new { planId }).Expect(HttpStatusCode.OK);
        }

        var first = await PageAsync(staff.Client, "/Contracts?status=Pending", 1, 2);
        var second = await PageAsync(staff.Client, "/Contracts?status=Pending", 2, 2);

        Assert.True(first.Int("total") >= 3);
        Assert.Equal(2, first.GetProperty("items").Items().Count);
        Assert.All(first.GetProperty("items").Items(), i => Assert.Equal("Pending", i.GetProperty("contract").Str("status")));

        var firstIds = first.GetProperty("items").Items().Select(i => i.GetProperty("contract").Str("id")).ToHashSet();
        Assert.DoesNotContain(second.GetProperty("items").Items(), i => firstIds.Contains(i.GetProperty("contract").Str("id")));
    }

    // ---------- Comentários ----------

    [Fact]
    public async Task Lesson_comments_are_paged_newest_first()
    {
        var lessonId = await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática));
        var student = await _api.NewStudentAsync();
        var created = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var comment = await student.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Comments", new { content = $"Comentário {i}" }).ExpectJson();
            created.Add(comment.Str("id"));
            await Tick();
        }

        var first = await PageAsync(_api.Anonymous(), $"/Lessons/{lessonId}/Comments", 1, 2);
        Assert.Equal(3, first.Int("total"));
        Assert.Equal(2, first.GetProperty("items").Items().Count);

        var ids = await CollectIdsAsync(_api.Anonymous(), $"/Lessons/{lessonId}/Comments", 1);
        created.Reverse();
        Assert.Equal(created, ids);
    }

    [Fact]
    public async Task My_comments_are_paged_and_only_count_mine()
    {
        var lessonId = await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática));
        var mine = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        for (var i = 0; i < 3; i++)
            await mine.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Comments", new { content = $"Meu {i}" }).Expect(HttpStatusCode.OK);
        await other.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Comments", new { content = "De outra pessoa" }).Expect(HttpStatusCode.OK);

        var page = await PageAsync(mine.Client, "/Comments", 1, 2);

        Assert.Equal(3, page.Int("total"));
        Assert.Equal(2, page.GetProperty("items").Items().Count);
    }

    // ---------- Notas ----------

    [Fact]
    public async Task Notes_are_paged_and_the_color_filter_changes_the_total()
    {
        var lessonId = await _api.CreateLessonAsync(await _api.TopicIdAsync(Matters.Matemática));
        var student = await _api.NewStudentAsync();
        foreach (var color in new[] { "Blue", "Blue", "Red" })
        {
            await student.Client.PostAsJsonAsync($"/Lessons/{lessonId}/Notes", new { title = "Nota", color }).Expect(HttpStatusCode.OK);
            await Tick();
        }

        var all = await PageAsync(student.Client, "/Notes", 1, 2);
        Assert.Equal(3, all.Int("total"));
        Assert.Equal(2, all.GetProperty("items").Items().Count);

        var blue = await PageAsync(student.Client, "/Notes?color=Blue", 1, 1);
        Assert.Equal(2, blue.Int("total"));
        Assert.Single(blue.GetProperty("items").Items());

        var ids = await CollectIdsAsync(student.Client, "/Notes", 1);
        Assert.Equal(3, ids.Distinct().Count());   // nenhuma nota repetida entre as páginas
    }

    // ---------- Aulas (painel) ----------

    [Fact]
    public async Task The_lesson_panel_is_paged_in_lesson_order()
    {
        var admin = await _api.AdminAsync();
        var topicId = await _api.TopicIdAsync(Matters.Matemática);
        var marker = $"Paginacao{Guid.NewGuid():N}"[..20];
        for (var i = 0; i < 3; i++) await _api.CreateLessonAsync(topicId, $"{marker} aula {i}");

        var first = await PageAsync(admin, $"/Controlpanel/Lessons?search={marker}", 1, 2);
        var second = await PageAsync(admin, $"/Controlpanel/Lessons?search={marker}", 2, 2);

        Assert.Equal(3, first.Int("total"));
        Assert.Equal(2, first.GetProperty("items").Items().Count);
        Assert.Single(second.GetProperty("items").Items());

        var orders = first.GetProperty("items").Items().Concat(second.GetProperty("items").Items()).Select(i => i.Int("order")).ToList();
        Assert.Equal(orders.OrderBy(o => o).ToList(), orders);
    }

    [Fact]
    public async Task The_lesson_panel_search_and_filters_narrow_the_results()
    {
        var admin = await _api.AdminAsync();
        var mathTopic = await _api.TopicIdAsync(Matters.Matemática);
        var physicsTopic = await _api.TopicIdAsync(Matters.Física);
        var marker = $"Filtro{Guid.NewGuid():N}"[..16];
        await _api.CreateLessonAsync(mathTopic, $"{marker} matemática");
        await _api.CreateLessonAsync(physicsTopic, $"{marker} física");

        Assert.Equal(2, (await admin.GetAsync($"/Controlpanel/Lessons?search={marker}").ExpectJson()).Int("total"));
        Assert.Equal(1, (await admin.GetAsync($"/Controlpanel/Lessons?search={marker}&matter={TestData.Q(Matters.Física)}").ExpectJson()).Int("total"));
        Assert.Equal(1, (await admin.GetAsync($"/Controlpanel/Lessons?search={marker}&topicId={mathTopic}").ExpectJson()).Int("total"));
        Assert.Equal(0, (await admin.GetAsync("/Controlpanel/Lessons?search=nada-com-esse-titulo-xyz").ExpectJson()).Int("total"));
    }

    // ---------- Listas oficiais ----------

    [Fact]
    public async Task Official_lists_are_paged_without_repeating_items()
    {
        var staff = await _api.NewStaffAsync();
        var topicId = await _api.TopicIdAsync(Matters.Matemática);
        var questionId = await _api.CreateQuestionAsync(topicId);
        for (var i = 0; i < 3; i++) await _api.CreateListAsync(Matters.Matemática, new[] { questionId });

        var first = await PageAsync(staff.Client, "/Lists", 1, 2);
        var second = await PageAsync(staff.Client, "/Lists", 2, 2);

        Assert.True(first.Int("total") >= 3);
        Assert.Equal(2, first.GetProperty("items").Items().Count);
        var firstIds = first.GetProperty("items").Items().Select(i => i.Int("id")).ToHashSet();
        Assert.DoesNotContain(second.GetProperty("items").Items(), i => firstIds.Contains(i.Int("id")));
    }
}
