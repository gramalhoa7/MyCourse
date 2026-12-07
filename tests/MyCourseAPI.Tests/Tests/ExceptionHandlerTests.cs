using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using MyCourse.Services;

namespace MyCourseAPI.Tests.Tests;

// Testa a classe GlobalExceptionHandler sozinha, sem subir a API: monta uma requisição de mentira,
// entrega uma exceção e confere o que ela respondeu.
public class ExceptionHandlerTests
{
    private sealed class FakeEnvironment : IHostEnvironment
    {
        public FakeEnvironment(string name) => EnvironmentName = name;
        public string EnvironmentName { get; set; }
        public string ApplicationName { get; set; } = "MyCourseAPI";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private record Result(bool Handled, int Status, string ContentType, JsonElement? Body);

    private static async Task<Result> RunAsync(Exception exception, string environment = "Production", bool clientGaveUp = false)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = "GET";
        http.Request.Path = "/rota";
        http.Response.Body = new MemoryStream();
        if (clientGaveUp) http.RequestAborted = new CancellationToken(canceled: true);

        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance, new FakeEnvironment(environment));
        var handled = await handler.TryHandleAsync(http, exception, CancellationToken.None);

        http.Response.Body.Position = 0;
        var text = await new StreamReader(http.Response.Body).ReadToEndAsync();
        JsonElement? body = null;
        if (text.Length > 0)
        {
            using var document = JsonDocument.Parse(text);
            body = document.RootElement.Clone();
        }

        return new Result(handled, http.Response.StatusCode, http.Response.ContentType ?? "", body);
    }

    [Fact]
    public async Task Unexpected_exception_becomes_a_500_problem_with_a_trace_id()
    {
        var result = await RunAsync(new InvalidOperationException("segredo interno"));

        Assert.True(result.Handled);
        Assert.Equal(500, result.Status);
        Assert.StartsWith("application/problem+json", result.ContentType);
        Assert.Equal(500, result.Body!.Value.Int("status"));
        Assert.False(string.IsNullOrWhiteSpace(result.Body.Value.Str("title")));
        Assert.False(string.IsNullOrWhiteSpace(result.Body.Value.Str("traceId")));
    }

    [Fact]
    public async Task In_production_the_response_does_not_leak_the_exception_details()
    {
        var result = await RunAsync(new InvalidOperationException("segredo interno"), environment: "Production");

        Assert.False(result.Body!.Value.Has("detail"));
        Assert.DoesNotContain("segredo interno", result.Body.Value.GetRawText());
        Assert.DoesNotContain("InvalidOperationException", result.Body.Value.GetRawText());
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public async Task In_development_and_tests_the_response_shows_what_went_wrong(string environment)
    {
        var result = await RunAsync(new InvalidOperationException("segredo interno"), environment);

        var detail = result.Body!.Value.Str("detail");
        Assert.Contains("InvalidOperationException", detail);
        Assert.Contains("segredo interno", detail);
    }

    [Fact]
    public async Task Database_conflict_becomes_a_409()
    {
        var result = await RunAsync(new DbUpdateException("UNIQUE constraint failed", new Exception()));

        Assert.Equal(409, result.Status);
        Assert.Equal(409, result.Body!.Value.Int("status"));
    }

    [Fact]
    public async Task Concurrent_edit_becomes_a_409_with_its_own_message()
    {
        var conflict = await RunAsync(new DbUpdateException("x", new Exception()));
        var concurrency = await RunAsync(new DbUpdateConcurrencyException("x"));

        Assert.Equal(409, concurrency.Status);
        Assert.NotEqual(conflict.Body!.Value.Str("title"), concurrency.Body!.Value.Str("title"));
    }

    [Fact]
    public async Task Bad_request_keeps_its_own_status()
    {
        var result = await RunAsync(new BadHttpRequestException("JSON inválido", StatusCodes.Status400BadRequest));

        Assert.Equal(400, result.Status);

        var tooLarge = await RunAsync(new BadHttpRequestException("Corpo grande demais", StatusCodes.Status413PayloadTooLarge));
        Assert.Equal(413, tooLarge.Status);
    }

    [Fact]
    public async Task Cancelled_request_is_ignored_without_writing_a_response()
    {
        var result = await RunAsync(new OperationCanceledException(), clientGaveUp: true);

        Assert.True(result.Handled);
        Assert.Null(result.Body);
        Assert.Equal(200, result.Status);   // não mexeu no status: ninguém está esperando resposta
    }

    [Fact]
    public async Task Cancellation_that_is_not_from_the_client_is_a_real_error()
    {
        // Um timeout interno, por exemplo, lança OperationCanceledException sem o cliente ter desistido
        var result = await RunAsync(new OperationCanceledException(), clientGaveUp: false);

        Assert.Equal(500, result.Status);
    }
}
