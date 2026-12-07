using Microsoft.EntityFrameworkCore;
using MyCourse.Data;
using MyCourse.Models;

namespace MyCourse.Services;

// Token já emitido continua válido até expirar. Este middleware fecha essa brecha:
// a cada requisição de alguém logado, confere se a conta ainda existe e está ativa.
// Custo: uma consulta pequena por requisição (se pesar um dia, dá para guardar em cache por ~1 min).
public class ActiveUserMiddleware
{
    private readonly RequestDelegate _next;

    public ActiveUserMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext http, DBContext context)
    {
        if (http.User.Identity?.IsAuthenticated == true)
        {
            var text = http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

            if (!Guid.TryParse(text, out var userId))
            {
                await Reject(http);
                return;
            }

            var status = await context.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => u.Status)
                .FirstOrDefaultAsync();

            // status nulo = conta não existe mais
            if (status == null || status == "Inactive")
            {
                await Reject(http);
                return;
            }
        }

        await _next(http);
    }

    private static Task Reject(HttpContext http)
    {
        http.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return http.Response.WriteAsJsonAsync(new { error = "This account is inactive." });
    }
}

public static class ActiveUserMiddlewareExtensions
{
    public static IApplicationBuilder UseActiveUserCheck(this IApplicationBuilder app) =>
        app.UseMiddleware<ActiveUserMiddleware>();
}
