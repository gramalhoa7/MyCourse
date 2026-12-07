namespace MyCourseAPI.Tests.Tests;

// Preferências do aluno (tema, tamanho do texto, acessibilidade...)
[Collection(ApiCollection.Name)]
public class SettingsTests
{
    private readonly ApiFactory _api;
    public SettingsTests(ApiFactory api) => _api = api;

    [Fact]
    public async Task Get_settings_creates_the_defaults_on_first_use()
    {
        var student = await _api.NewStudentAsync();

        var settings = await student.Client.GetAsync("/Settings").ExpectJson();

        Assert.True(settings.Bool("darkTheme"));
        Assert.True(settings.Bool("emailNotifications"));
        Assert.True(settings.Bool("autoPlayNextVideo"));
        Assert.Equal("Medium", settings.Str("textSize"));
        Assert.False(settings.Bool("highContrast"));
        Assert.False(settings.Bool("reduceMotion"));
    }

    [Fact]
    public async Task Patch_changes_only_the_sent_fields_and_persists()
    {
        var student = await _api.NewStudentAsync();

        var patched = await student.Client.PatchJsonAsync("/Settings", new { darkTheme = false, textSize = "Large" }).ExpectJson();
        Assert.False(patched.Bool("darkTheme"));
        Assert.Equal("Large", patched.Str("textSize"));
        Assert.True(patched.Bool("emailNotifications"));   // não mexeu

        var again = await student.Client.GetAsync("/Settings").ExpectJson();
        Assert.False(again.Bool("darkTheme"));
        Assert.Equal("Large", again.Str("textSize"));
    }

    [Fact]
    public async Task Patch_with_an_empty_body_changes_nothing()
    {
        var student = await _api.NewStudentAsync();

        var settings = await student.Client.PatchJsonAsync("/Settings", new { }).ExpectJson();

        Assert.True(settings.Bool("darkTheme"));
        Assert.Equal("Medium", settings.Str("textSize"));
    }

    [Fact]
    public async Task Patch_rejects_an_invalid_text_size()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PatchJsonAsync("/Settings", new { textSize = 99 }).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Reset_brings_everything_back_to_the_defaults()
    {
        var student = await _api.NewStudentAsync();
        await student.Client.PatchJsonAsync("/Settings", new { darkTheme = false, highContrast = true, textSize = "Small" })
            .Expect(HttpStatusCode.OK);

        var reset = await student.Client.PostEmptyAsync("/Settings/Reset").ExpectJson();

        Assert.True(reset.Bool("darkTheme"));
        Assert.False(reset.Bool("highContrast"));
        Assert.Equal("Medium", reset.Str("textSize"));
    }

    [Fact]
    public async Task Settings_are_separate_for_each_student()
    {
        var a = await _api.NewStudentAsync();
        var b = await _api.NewStudentAsync();

        await a.Client.PatchJsonAsync("/Settings", new { darkTheme = false }).Expect(HttpStatusCode.OK);

        var bSettings = await b.Client.GetAsync("/Settings").ExpectJson();
        Assert.True(bSettings.Bool("darkTheme"));
    }

    [Fact]
    public async Task Settings_routes_require_login()
    {
        await _api.Anonymous().GetAsync("/Settings").Expect(HttpStatusCode.Unauthorized);
        await _api.Anonymous().PatchJsonAsync("/Settings", new { darkTheme = false }).Expect(HttpStatusCode.Unauthorized);
        await _api.Anonymous().PostEmptyAsync("/Settings/Reset").Expect(HttpStatusCode.Unauthorized);
    }
}
