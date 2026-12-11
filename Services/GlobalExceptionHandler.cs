using System.Diagnostics;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MyCourse.Services;

// Ponto único para qualquer erro que as rotas não trataram.
// Faz três coisas: registra o erro no log (com o código de rastreio), escolhe o status certo
// e responde um JSON padronizado (ProblemDetails) SEM expor detalhes internos em produção.
public class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;
    private readonly IHostEnvironment _environment;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IHostEnvironment environment)
    {
        _logger = logger;
        _environment = environment;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken cancellationToken)
    {
        // A pessoa fechou a aba ou cancelou a chamada: não é erro nosso e não há ninguém para responder
        if (exception is OperationCanceledException && http.RequestAborted.IsCancellationRequested)
        {
            _logger.LogDebug("{Method} {Path} cancelada pelo cliente", http.Request.Method, http.Request.Path);
            return true;
        }

        var traceId = Activity.Current?.Id ?? http.TraceIdentifier;
        var (status, title, level) = Classify(exception);

        // O erro completo (com stack trace) fica só no log. O traceId liga a resposta ao log.
        _logger.Log(level, exception, "{Method} {Path} falhou com {Status} (trace {TraceId})",
            http.Request.Method, http.Request.Path, status, traceId);

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title
        };
        problem.Extensions["traceId"] = traceId;

        // Em desenvolvimento (e nos testes) mostra qual foi o erro, para ajudar a achar o problema
        if (_environment.IsDevelopment() || _environment.IsEnvironment("Testing"))
        {
            problem.Detail = $"{exception.GetType().Name}: {exception.Message}";
        }

        http.Response.StatusCode = status;
        await ReapplyCorsAsync(http);
        await http.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", cancellationToken);
        return true;
    }

    // Ao tratar um erro, o ASP.NET limpa a resposta, inclusive os cabeçalhos de CORS. Sem eles o navegador
    // esconde o erro do front ("blocked by CORS policy") e ninguém vê que foi um 500. Por isso aplicamos de novo.
    private static async Task ReapplyCorsAsync(HttpContext http)
    {
        var corsService = http.RequestServices?.GetService<ICorsService>();
        var policyProvider = http.RequestServices?.GetService<ICorsPolicyProvider>();
        if (corsService == null || policyProvider == null || !http.Request.Headers.ContainsKey("Origin")) return;

        var policy = await policyProvider.GetPolicyAsync(http, policyName: null);   // null = a política padrão
        if (policy == null) return;

        corsService.ApplyResult(corsService.EvaluatePolicy(http, policy), http.Response);
    }

    private static (int Status, string Title, LogLevel Level) Classify(Exception exception) => exception switch
    {
        // JSON quebrado ou parâmetro inválido (o ASP.NET já traz o status certo)
        BadHttpRequestException bad =>
            (bad.StatusCode, "A requisição está inválida.", LogLevel.Warning),

        // Duas pessoas mexeram no mesmo registro ao mesmo tempo (precisa vir antes do DbUpdateException)
        DbUpdateConcurrencyException =>
            (StatusCodes.Status409Conflict, "O registro foi alterado por outra pessoa. Recarregue e tente de novo.", LogLevel.Warning),

        // Chave duplicada, registro em uso por outro...
        DbUpdateException =>
            (StatusCodes.Status409Conflict, "Não foi possível salvar: o registro conflita com outro ou está em uso.", LogLevel.Error),

        _ =>
            (StatusCodes.Status500InternalServerError, "Erro interno. Tente novamente em instantes.", LogLevel.Error)
    };
}
