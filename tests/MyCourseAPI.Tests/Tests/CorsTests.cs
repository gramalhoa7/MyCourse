namespace MyCourseAPI.Tests.Tests;

// CORS ligado de verdade na API: o navegador só deixa o front ler a resposta se estes cabeçalhos vierem
[Collection(ApiCollection.Name)]
public class CorsTests
{
    private const string Evil = "https://site-malicioso.com";
    private const string LovableApp = "https://meu-app.lovable.app";

    private readonly ApiFactory _api;
    public CorsTests(ApiFactory api) => _api = api;

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;

    private static HttpRequestMessage Preflight(string origin, string method = "POST", string path = "/Plans")
    {
        var request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");
        return request;
    }

    private static HttpRequestMessage Get(string path, string origin)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Origin", origin);
        return request;
    }

    // ---------- Preflight (o OPTIONS que o navegador faz antes de POST, PUT, DELETE e de chamadas com token) ----------

    [Theory]
    [InlineData(ApiFactory.AllowedOrigin)]
    [InlineData(LovableApp)]
    public async Task Preflight_from_an_allowed_origin_is_accepted(string origin)
    {
        var response = await _api.Anonymous().SendAsync(Preflight(origin)).Expect(HttpStatusCode.NoContent);

        Assert.Equal(origin, Header(response, "Access-Control-Allow-Origin"));
        Assert.Contains("authorization", Header(response, "Access-Control-Allow-Headers"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("POST", Header(response, "Access-Control-Allow-Methods"));
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task Preflight_accepts_all_the_methods_the_api_uses(string method)
    {
        var response = await _api.Anonymous().SendAsync(Preflight(ApiFactory.AllowedOrigin, method, "/Profile")).ReadResponse();

        Assert.Equal(ApiFactory.AllowedOrigin, Header(response, "Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Preflight_from_an_unknown_origin_gets_no_permission_headers()
    {
        var response = await _api.Anonymous().SendAsync(Preflight(Evil)).ReadResponse();

        Assert.Null(Header(response, "Access-Control-Allow-Origin"));
    }

    // ---------- Chamadas de verdade ----------

    [Theory]
    [InlineData(ApiFactory.AllowedOrigin)]
    [InlineData(LovableApp)]
    public async Task Response_to_an_allowed_origin_carries_the_allow_header(string origin)
    {
        var response = await _api.Anonymous().SendAsync(Get("/Plans", origin)).Expect(HttpStatusCode.OK);

        Assert.Equal(origin, Header(response, "Access-Control-Allow-Origin"));
    }

    [Theory]
    [InlineData(Evil)]
    [InlineData("http://meu-app.lovable.app")]        // sufixo liberado só para https
    [InlineData("https://evillovable.app")]
    public async Task Response_to_an_unknown_origin_has_no_allow_header(string origin)
    {
        var response = await _api.Anonymous().SendAsync(Get("/Plans", origin)).Expect(HttpStatusCode.OK);

        Assert.Null(Header(response, "Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Calls_without_an_origin_header_are_not_affected()
    {
        var response = await _api.Anonymous().GetAsync("/Plans").Expect(HttpStatusCode.OK);

        Assert.Null(Header(response, "Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task The_content_disposition_header_is_exposed_to_the_front()
    {
        var response = await _api.Anonymous().SendAsync(Get("/Plans", ApiFactory.AllowedOrigin)).Expect(HttpStatusCode.OK);

        Assert.Contains("Content-Disposition", Header(response, "Access-Control-Expose-Headers"));
    }

    // ---------- Erros também precisam levar o CORS, senão o front só vê "blocked by CORS policy" ----------

    [Fact]
    public async Task A_401_still_carries_the_cors_headers()
    {
        var response = await _api.Anonymous().SendAsync(Get("/Profile", ApiFactory.AllowedOrigin)).Expect(HttpStatusCode.Unauthorized);

        Assert.Equal(ApiFactory.AllowedOrigin, Header(response, "Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task A_403_still_carries_the_cors_headers()
    {
        var student = await _api.NewStudentAsync();

        var response = await student.Client.SendAsync(Get("/AllPlans", ApiFactory.AllowedOrigin)).Expect(HttpStatusCode.Forbidden);

        Assert.Equal(ApiFactory.AllowedOrigin, Header(response, "Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task A_500_still_carries_the_cors_headers()
    {
        var user = await _api.NewStudentAsync();
        var request = new HttpRequestMessage(HttpMethod.Post, "/Profile/Photo")
        {
            Content = TestData.FileForm(TestData.PngBytes(), "foto.png", "image/png")
        };
        request.Headers.Add("Origin", ApiFactory.AllowedOrigin);

        HttpResponseMessage response;
        _api.Faults.PhotoStorageThrows = true;
        try
        {
            response = await user.Client.SendAsync(request).Expect(HttpStatusCode.InternalServerError);
        }
        finally
        {
            _api.Faults.PhotoStorageThrows = false;
        }

        Assert.Equal(ApiFactory.AllowedOrigin, Header(response, "Access-Control-Allow-Origin"));
    }
}
