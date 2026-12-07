namespace MyCourseAPI.Tests.Tests;

// Rotas do Identity (/register, /login, /refresh, /manage/info), /Logout e a proteção das rotas
[Collection(ApiCollection.Name)]
public class AuthTests
{
    private readonly ApiFactory _api;
    public AuthTests(ApiFactory api) => _api = api;

    private static string NewEmail() => $"auth-{Guid.NewGuid():N}@teste.com";

    [Fact]
    public async Task Register_creates_account_and_login_returns_tokens()
    {
        var email = NewEmail();

        await _api.Anonymous().PostAsJsonAsync("/register", new { email, password = ApiFactory.DefaultPassword })
            .Expect(HttpStatusCode.OK);

        var login = await _api.LoginRawAsync(email, ApiFactory.DefaultPassword);
        Assert.False(string.IsNullOrWhiteSpace(login.Str("accessToken")));
        Assert.False(string.IsNullOrWhiteSpace(login.Str("refreshToken")));
    }

    [Fact]
    public async Task Register_with_existing_email_is_rejected()
    {
        var email = NewEmail();
        var api = _api.Anonymous();

        await api.PostAsJsonAsync("/register", new { email, password = ApiFactory.DefaultPassword }).Expect(HttpStatusCode.OK);
        await api.PostAsJsonAsync("/register", new { email, password = ApiFactory.DefaultPassword }).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Register_with_weak_password_is_rejected()
    {
        await _api.Anonymous().PostAsJsonAsync("/register", new { email = NewEmail(), password = "123" })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Register_with_invalid_email_is_rejected()
    {
        await _api.Anonymous().PostAsJsonAsync("/register", new { email = "isso-nao-e-email", password = ApiFactory.DefaultPassword })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Login_with_wrong_password_returns_401()
    {
        var user = await _api.NewStudentAsync();

        await _api.Anonymous().PostAsJsonAsync("/login", new { email = user.Email, password = "Errada@123" })
            .Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_with_unknown_email_returns_401()
    {
        await _api.Anonymous().PostAsJsonAsync("/login", new { email = NewEmail(), password = ApiFactory.DefaultPassword })
            .Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Protected_route_without_token_returns_401()
    {
        await _api.Anonymous().GetAsync("/Profile").Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Protected_route_with_invalid_token_returns_401()
    {
        var client = _api.Anonymous();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "token-inventado");

        await client.GetAsync("/Profile").Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_returns_a_new_access_token()
    {
        var user = await _api.NewStudentAsync();
        var login = await _api.LoginRawAsync(user.Email, ApiFactory.DefaultPassword);

        var refreshed = await _api.Anonymous()
            .PostAsJsonAsync("/refresh", new { refreshToken = login.Str("refreshToken") })
            .ExpectJson();

        Assert.False(string.IsNullOrWhiteSpace(refreshed.Str("accessToken")));
    }

    [Fact]
    public async Task Refresh_with_invalid_token_returns_401()
    {
        await _api.Anonymous().PostAsJsonAsync("/refresh", new { refreshToken = "invalido" })
            .Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Manage_info_returns_the_logged_user_email()
    {
        var user = await _api.NewStudentAsync();

        var info = await user.Client.GetAsync("/manage/info").ExpectJson();

        Assert.Equal(user.Email, info.Str("email"));
    }

    [Fact]
    public async Task Logout_returns_200()
    {
        var user = await _api.NewStudentAsync();

        await user.Client.PostAsJsonAsync("/Logout", new { }).Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Admin_account_is_created_by_the_seeder_with_the_admin_role()
    {
        var admin = await _api.AdminAsync();

        var roles = await admin.GetAsync("/Profile/Roles").ExpectJson();

        Assert.Contains("Admin", roles.GetProperty("inDatabase").Strings());
        Assert.Contains("Admin", roles.GetProperty("inToken").Strings());
    }
}
