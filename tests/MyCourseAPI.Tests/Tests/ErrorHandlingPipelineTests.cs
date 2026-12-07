namespace MyCourseAPI.Tests.Tests;

// Confere que o tratamento global de erros está ligado de verdade na API (Program.cs)
[Collection(ApiCollection.Name)]
public class ErrorHandlingPipelineTests
{
    private readonly ApiFactory _api;
    public ErrorHandlingPipelineTests(ApiFactory api) => _api = api;

    [Fact]
    public async Task A_route_that_blows_up_returns_a_standard_500_and_the_api_keeps_working()
    {
        var user = await _api.NewStudentAsync();
        var photo = TestData.FileForm(TestData.PngBytes(), "foto.png", "image/png");

        HttpResponseMessage response;
        _api.Faults.PhotoStorageThrows = true;
        try
        {
            response = await user.Client.PostAsync("/Profile/Photo", photo);
        }
        finally
        {
            _api.Faults.PhotoStorageThrows = false;
        }

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.ReadJson();
        Assert.Equal(500, problem.Int("status"));
        Assert.False(string.IsNullOrWhiteSpace(problem.Str("title")));
        Assert.False(string.IsNullOrWhiteSpace(problem.Str("traceId")));
        Assert.Contains(FaultyPhotoStorage.SecretMessage, problem.Str("detail"));   // nos testes o detalhe aparece

        // Depois do erro a API continua funcionando normalmente
        await user.Client.GetAsync("/Profile").Expect(HttpStatusCode.OK);
        await user.Client.PostAsync("/Profile/Photo", TestData.FileForm(TestData.PngBytes(), "foto.png", "image/png"))
            .Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Malformed_json_still_returns_400_and_not_500()
    {
        var admin = await _api.AdminAsync();
        var broken = new StringContent("{ isso não é json", System.Text.Encoding.UTF8, "application/json");

        await admin.PostAsync("/Plans", broken).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Unknown_route_returns_404_with_a_json_body()
    {
        var response = await _api.Anonymous().GetAsync("/essa-rota-nao-existe").Expect(HttpStatusCode.NotFound);

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(404, (await response.ReadJson()).Int("status"));
    }

    [Fact]
    public async Task Missing_login_returns_401_with_a_json_body()
    {
        var response = await _api.Anonymous().GetAsync("/Profile").Expect(HttpStatusCode.Unauthorized);

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(401, (await response.ReadJson()).Int("status"));
    }

    [Fact]
    public async Task Missing_permission_returns_403_with_a_json_body()
    {
        var student = await _api.NewStudentAsync();

        var response = await student.Client.GetAsync("/AllPlans").Expect(HttpStatusCode.Forbidden);

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(403, (await response.ReadJson()).Int("status"));
    }
}
