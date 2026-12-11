using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using MyCourse.Data;
using MyCourse.Models;

namespace MyCourse.Routes;

public static class QuestionAnswersRoute
{
    public static void QuestionAnswersRoutes(this WebApplication app)
    {
        // Aluno responde uma questão. O servidor corrige e devolve se acertou.
        // Cada envio vira uma tentativa no histórico (o aluno pode tentar de novo).
        app.MapPost("Questions/{id:int}/Answers", async (DBContext context, int id, QuestionAnswersRequest req,
            UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var letter = char.ToUpperInvariant(req.Letter);
            if (letter < 'A' || letter > 'Z')
                return Results.BadRequest("Letter must be between A and Z.");

            // A matéria da questão decide se o aluno pode responder (e ver o gabarito)
            var matter = await context.Questions
                .Where(q => q.Id == id)
                .Select(q => (Matters?)q.Topic.Branch.Matter)
                .FirstOrDefaultAsync();
            if (matter == null) return Results.NotFound();
            if (!await context.HasAccessAsync(user, userId.Value, matter.Value))
                return RouteHelpers.NoAccess();

            var alternatives = await context.Alternatives
                .Where(a => a.QuestionId == id)
                .Select(a => new { a.Letter, a.IsCorrect })
                .ToListAsync();

            if (alternatives.Count == 0)
            {
                // Pode ser questão inexistente ou discursiva (sem alternativas)
                if (!await context.Questions.AnyAsync(q => q.Id == id))
                    return Results.NotFound();
                return Results.BadRequest("This is a written-answer question and cannot be graded automatically.");
            }

            var chosen = alternatives.FirstOrDefault(a => a.Letter == letter);
            if (chosen == null)
                return Results.BadRequest("This question has no alternative with that letter.");

            var answer = new QuestionAnswers
            {
                UserId = userId.Value,
                QuestionId = id,
                Letter = letter,
                IsCorrect = chosen.IsCorrect
            };

            context.QuestionAnswers.Add(answer);
            await context.SaveChangesAsync();

            var attempt = await context.QuestionAnswers
                .CountAsync(a => a.UserId == userId && a.QuestionId == id);

            return Results.Ok(new
            {
                answer.Id,
                answer.Letter,
                answer.IsCorrect,
                CorrectLetter = alternatives.First(a => a.IsCorrect).Letter,
                Attempt = attempt
            });
        }).RequireAuthorization().RequireRateLimiting("Per-User");

        // Minhas tentativas em uma questão (da mais recente para a mais antiga)
        app.MapGet("Questions/{id:int}/Answers", async (DBContext context, int id,
            UserManager<Users> userManager, ClaimsPrincipal user) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            if (!await context.Questions.AnyAsync(q => q.Id == id))
                return Results.NotFound();

            var answers = await context.QuestionAnswers
                .AsNoTracking()
                .Where(a => a.UserId == userId && a.QuestionId == id)
                .OrderByDescending(a => a.AnsweredAt)
                .Select(a => new { a.Id, a.Letter, a.IsCorrect, a.AnsweredAt })
                .ToListAsync();

            return Results.Ok(answers);
        }).RequireAuthorization().RequireRateLimiting("Per-User");

        // Meu histórico geral, com filtro por matéria e páginas. Alimenta as estatísticas.
        app.MapGet("Questions/Answers/Mine", async (DBContext context, UserManager<Users> userManager, ClaimsPrincipal user,
            Matters? matter, int? page, int? pageSize) =>
        {
            var userId = userManager.GetCurrentUserId(user);
            if (userId == null) return Results.Unauthorized();

            var query = context.QuestionAnswers
                .AsNoTracking()
                .Where(a => a.UserId == userId);

            if (matter != null)
                query = query.Where(a => a.Question.Topic.Branch.Matter == matter);

            var size = Math.Clamp(pageSize ?? 20, 1, 100);
            var current = Math.Max(page ?? 1, 1);

            var total = await query.CountAsync();
            var correct = await query.CountAsync(a => a.IsCorrect);

            var items = await query
                .OrderByDescending(a => a.AnsweredAt)
                .Skip((current - 1) * size)
                .Take(size)
                .Select(a => new
                {
                    a.Id,
                    a.QuestionId,
                    Topic = a.Question.Topic.Name,
                    Matter = a.Question.Topic.Branch.Matter,
                    a.Letter,
                    a.IsCorrect,
                    a.AnsweredAt
                })
                .ToListAsync();

            return Results.Ok(new { total, correct, page = current, pageSize = size, items });
        }).RequireAuthorization().RequireRateLimiting("Per-User");
    }
}
