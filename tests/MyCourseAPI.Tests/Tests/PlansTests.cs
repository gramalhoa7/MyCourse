namespace MyCourseAPI.Tests.Tests;

// Planos de assinatura
[Collection(ApiCollection.Name)]
public class PlansTests
{
    private readonly ApiFactory _api;
    public PlansTests(ApiFactory api) => _api = api;

    private static object Body(string? name = null, decimal price = 49.9m, int timeSpanId = 3,
        string[]? matters = null, bool highlight = false, int? order = null) => new
    {
        name = name ?? TestData.Unique("Plano"),
        description = "Descrição",
        price,
        planTimeSpanId = timeSpanId,
        matters = matters ?? new[] { TestData.Mat },
        highlight,
        order
    };

    private async Task<JsonElement> CreateAsync(object body, HttpClient? client = null)
    {
        client ??= await _api.AdminAsync();
        return await client.PostAsJsonAsync("/Plans", body).ExpectJson();
    }

    private async Task<JsonElement> PublicListAsync() => await _api.Anonymous().GetAsync("/Plans").ExpectJson();

    // ---------- Listar ----------

    [Fact]
    public async Task Public_list_is_open_and_shows_only_active_plans()
    {
        var admin = await _api.AdminAsync();
        var plan = await CreateAsync(Body());
        var id = plan.Int("id");
        await admin.DeleteAsync($"/Plans/{id}").Expect(HttpStatusCode.OK);

        var list = await PublicListAsync();

        Assert.False(list.ContainsId(id));
    }

    [Fact]
    public async Task All_plans_includes_inactive_ones_for_the_team()
    {
        var admin = await _api.AdminAsync();
        var id = (await CreateAsync(Body())).Int("id");
        await admin.DeleteAsync($"/Plans/{id}").Expect(HttpStatusCode.OK);

        var all = await admin.GetAsync("/AllPlans").ExpectJson();

        Assert.False(all.ById(id).Bool("status"));
    }

    [Fact]
    public async Task All_plans_is_forbidden_for_students_and_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync("/AllPlans").Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().GetAsync("/AllPlans").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Criar ----------

    [Fact]
    public async Task Admin_creates_a_plan()
    {
        var plan = await CreateAsync(Body(name: "  Plano Extensivo  ", price: 99.9m, timeSpanId: 1));

        Assert.Equal("Plano Extensivo", plan.Str("name"));
        Assert.Equal(1, plan.Int("planTimeSpanId"));
        Assert.True(plan.Bool("status"));
        Assert.Equal(new[] { TestData.Mat }, plan.GetProperty("matters").Strings());
    }

    [Fact]
    public async Task Staff_can_create_a_plan()
    {
        var staff = await _api.NewStaffAsync();

        await staff.Client.PostAsJsonAsync("/Plans", Body()).Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Create_plan_removes_repeated_matters()
    {
        var plan = await CreateAsync(Body(matters: new[] { TestData.Mat, TestData.Mat, TestData.Fis }));

        Assert.Equal(2, plan.GetProperty("matters").Items().Count);
    }

    [Fact]
    public async Task Create_plan_rejects_blank_name()
    {
        var admin = await _api.AdminAsync();

        await admin.PostAsJsonAsync("/Plans", Body(name: "  ")).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_plan_rejects_negative_price()
    {
        var admin = await _api.AdminAsync();

        await admin.PostAsJsonAsync("/Plans", Body(price: -1m)).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_plan_rejects_unknown_time_span()
    {
        var admin = await _api.AdminAsync();

        await admin.PostAsJsonAsync("/Plans", Body(timeSpanId: 999)).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_plan_rejects_empty_matters()
    {
        var admin = await _api.AdminAsync();

        await admin.PostAsJsonAsync("/Plans", Body(matters: Array.Empty<string>())).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_plan_rejects_invalid_matter()
    {
        var admin = await _api.AdminAsync();

        await admin.PostAsJsonAsync("/Plans", new
        {
            name = "Plano", description = "x", price = 10, planTimeSpanId = 3, matters = new[] { 99 }
        }).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Student_cannot_create_a_plan_and_anonymous_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync("/Plans", Body()).Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().PostAsJsonAsync("/Plans", Body()).Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Ordem e destaque ----------

    [Fact]
    public async Task Creating_a_plan_in_a_taken_position_pushes_the_others_down()
    {
        var a = await CreateAsync(Body());
        var aOrder = a.Int("order");

        var b = await CreateAsync(Body(order: aOrder));

        var list = await PublicListAsync();
        Assert.Equal(aOrder, list.ById(b.Int("id")).Int("order"));
        Assert.Equal(aOrder + 1, list.ById(a.Int("id")).Int("order"));
    }

    [Fact]
    public async Task Only_one_plan_can_be_highlighted()
    {
        var first = await CreateAsync(Body(highlight: true));
        var second = await CreateAsync(Body(highlight: true));

        var admin = await _api.AdminAsync();
        var all = await admin.GetAsync("/AllPlans").ExpectJson();

        Assert.False(all.ById(first.Int("id")).Bool("highlight"));
        Assert.True(all.ById(second.Int("id")).Bool("highlight"));
    }

    // ---------- Editar ----------

    [Fact]
    public async Task Edit_plan_changes_data_and_matters()
    {
        var admin = await _api.AdminAsync();
        var id = (await CreateAsync(Body(matters: new[] { TestData.Mat }))).Int("id");

        var edited = await admin.PutAsJsonAsync($"/Plans/{id}",
            Body(name: "Novo nome", price: 10m, timeSpanId: 2, matters: new[] { TestData.Fis })).ExpectJson();

        Assert.Equal("Novo nome", edited.Str("name"));
        Assert.Equal(2, edited.Int("planTimeSpanId"));
        Assert.Equal(new[] { TestData.Fis }, edited.GetProperty("matters").Strings());
    }

    [Fact]
    public async Task Edit_plan_moves_it_up_and_the_others_make_room()
    {
        var admin = await _api.AdminAsync();
        var a = await CreateAsync(Body());
        var b = await CreateAsync(Body());
        var c = await CreateAsync(Body());
        var aOrder = (await PublicListAsync()).ById(a.Int("id")).Int("order");

        await admin.PutAsJsonAsync($"/Plans/{c.Int("id")}", Body(order: aOrder)).Expect(HttpStatusCode.OK);

        var list = await PublicListAsync();
        Assert.Equal(aOrder, list.ById(c.Int("id")).Int("order"));
        Assert.Equal(aOrder + 1, list.ById(a.Int("id")).Int("order"));
        Assert.Equal(aOrder + 2, list.ById(b.Int("id")).Int("order"));
    }

    [Fact]
    public async Task Edit_plan_rejects_blank_name()
    {
        var admin = await _api.AdminAsync();
        var id = (await CreateAsync(Body())).Int("id");

        await admin.PutAsJsonAsync($"/Plans/{id}", Body(name: "")).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Edit_plan_rejects_unknown_time_span()
    {
        var admin = await _api.AdminAsync();
        var id = (await CreateAsync(Body())).Int("id");

        await admin.PutAsJsonAsync($"/Plans/{id}", Body(timeSpanId: 999)).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Edit_unknown_plan_returns_404()
    {
        var admin = await _api.AdminAsync();

        await admin.PutAsJsonAsync("/Plans/999999", Body()).Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Student_cannot_edit_a_plan_and_anonymous_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PutAsJsonAsync("/Plans/1", Body()).Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().PutAsJsonAsync("/Plans/1", Body()).Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Apagar ----------

    [Fact]
    public async Task Delete_plan_deactivates_it_and_closes_the_gap_in_the_order()
    {
        var admin = await _api.AdminAsync();
        var a = await CreateAsync(Body());
        var b = await CreateAsync(Body());
        var bOrderBefore = (await PublicListAsync()).ById(b.Int("id")).Int("order");

        await admin.DeleteAsync($"/Plans/{a.Int("id")}").Expect(HttpStatusCode.OK);

        var list = await PublicListAsync();
        Assert.False(list.ContainsId(a.Int("id")));
        Assert.Equal(bOrderBefore - 1, list.ById(b.Int("id")).Int("order"));
    }

    [Fact]
    public async Task Delete_unknown_plan_returns_404()
    {
        var admin = await _api.AdminAsync();

        await admin.DeleteAsync("/Plans/999999").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Student_cannot_delete_a_plan_and_anonymous_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.DeleteAsync("/Plans/1").Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().DeleteAsync("/Plans/1").Expect(HttpStatusCode.Unauthorized);
    }
}
