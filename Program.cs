using Microsoft.AspNetCore.Identity;
using MyCourse.Models;
using MyCourse.Data;
using MyCourse.Routes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;
using Scalar.AspNetCore;
using Microsoft.Extensions.FileProviders;
using MyCourse.Services;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using System.Security.Claims;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

// Atrás de proxy (hospedagem), o IP e o HTTPS reais chegam nos cabeçalhos X-Forwarded-*.
// Por segurança, só confia em proxies listados em ForwardedHeaders:KnownProxies.
// ForwardedHeaders:TrustAll=true confia em qualquer um (use só se a API NÃO for acessível direto, só pela hospedagem).
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
        options.KnownProxies.Add(IPAddress.Parse(proxy));
    if (builder.Configuration.GetValue<bool>("ForwardedHeaders:TrustAll"))
    {
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    }
});

builder.Services.AddEndpointsApiExplorer();

// Enums (cores das notas, matérias...) viajam como texto no JSON: "Blue" em vez de 7
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

// Usado para baixar as imagens das questões ao gerar o PDF
builder.Services.AddHttpClient();

// Fotos de perfil: hoje numa pasta do servidor; para trocar de lugar, mude só esta linha
builder.Services.AddSingleton<LocalPhotoStorage>();
builder.Services.AddSingleton<IPhotoStorage>(sp => sp.GetRequiredService<LocalPhotoStorage>());

builder.Services.AddDbContext<DBContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddIdentityApiEndpoints<Users>()
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<DBContext>();
builder.Services.AddAuthorization();

// Erros não previstos viram uma resposta JSON padronizada (ProblemDetails) e vão para o log
builder.Services.AddProblemDetails();
// Valida sozinho os atributos dos modelos de pedido ([Required], [Range]...) e responde 400 com a lista de erros.
// As regras que dependem do banco (ex.: "o TopicId existe?") continuam dentro das rotas.
builder.Services.AddValidation();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddFixedWindowLimiter(policyName: "Fixed", options =>
    {
        options.PermitLimit = 10;
        options.Window = TimeSpan.FromSeconds(5);
        options.QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst;
        options.QueueLimit = 2;
    });

    options.AddPolicy("Per-User", httpContext =>
    {
        // O id do usuário logado está no claim NameIdentifier (o mesmo que as rotas e o ActiveUserMiddleware usam).
        // O claim "userId" não existe no token, então antes todo mundo caía no balde "anonymous".
        string? userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!string.IsNullOrEmpty(userId))
        {
            // Usuário logado: cada um tem o seu próprio balde
            return RateLimitPartition.GetTokenBucketLimiter(userId, _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = 30,        // rajada: o front abre uma tela e dispara várias chamadas juntas
                TokensPerPeriod = 10,   // depois disso, ~60 por minuto
                ReplenishmentPeriod = TimeSpan.FromSeconds(10),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 2
            });
        }

        // Usuário não autenticado: um limite por endereço IP.
        // Antes era um único balde "anonymous" para o mundo todo: um visitante barulhento travava todos os outros.
        // Atrás de proxy/túnel o IP só é o do visitante se UseForwardedHeaders estiver configurado (ver pendências).
        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            $"anon:{ip}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromSeconds(10),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 2
            }
        );
    });

    // Login, cadastro, renovação de token e recuperação de senha: limite rígido por IP, sem fila.
    // Segura quem tenta adivinhar senhas ou criar contas em massa.
    options.AddPolicy("Auth", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            $"auth:{httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

// CORS: quais sites (front-ends) o navegador pode deixar chamarem a API.
// A lista vem da configuração (Cors:AllowedOrigins e Cors:AllowedOriginSuffixes), não do código.
var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
var corsSuffixes = builder.Configuration.GetSection("Cors:AllowedOriginSuffixes").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .SetIsOriginAllowed(origin => CorsOrigins.IsAllowed(origin, corsOrigins, corsSuffixes))
    .AllowAnyHeader()
    .AllowAnyMethod()
    // Sem isto o front não consegue ler o nome do arquivo ao baixar o PDF
    .WithExposedHeaders("Content-Disposition")));

var app = builder.Build();

// Só nos testes automáticos (Testing:CreateDatabase): cria as tabelas a partir do modelo,
// já que o banco de teste é SQLite em memória e não passa pelas migrations do SQL Server.
if (app.Configuration.GetValue<bool>("Testing:CreateDatabase"))
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<DBContext>().Database.EnsureCreated();
}

// Cria os papéis e promove a conta de Seed:AdminEmail
await RoleSeeder.SeedAsync(app.Services, app.Configuration);

app.UseForwardedHeaders();
// Precisa ser um dos primeiros: pega os erros de tudo que vem depois dele no pipeline
app.UseExceptionHandler();
// Dá corpo JSON também às respostas 401, 403 e 404 que saem sem corpo
app.UseStatusCodePages();

// Entrega as fotos enviadas em /uploads/... (só arquivos dessa pasta ficam públicos)
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(app.Services.GetRequiredService<LocalPhotoStorage>().Root),
    RequestPath = LocalPhotoStorage.RequestPath,
    OnPrepareResponse = ctx => ctx.Context.Response.Headers["X-Content-Type-Options"] = "nosniff"
});

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

// CORS vem ANTES da autenticação: assim até as respostas 401 e 403 levam os cabeçalhos de CORS
// e o front consegue ler o erro de verdade, em vez de um "blocked by CORS policy"
app.UseCors();

// Autenticação explícita, para o ActiveUserMiddleware entrar logo depois dela
app.UseAuthentication();
app.UseActiveUserCheck();

// Limite de requisições. Precisa vir DEPOIS da autenticação (a política "Per-User" lê o usuário logado)
// e depois do CORS (a resposta 429 também leva os cabeçalhos de CORS).
// Sem esta linha os .RequireRateLimiting(...) das rotas não fazem nada.
// Os testes automáticos desligam (RateLimiting:Enabled=false) porque disparam centenas de chamadas seguidas.
if (app.Configuration.GetValue("RateLimiting:Enabled", true))
{
    app.UseRateLimiter();
}

app.UseAuthorization();

app.MapIdentityApi<Users>().RequireRateLimiting("Auth");
app.MapPost("/Logout", async(SignInManager<Users> signInManager, [FromBody] object empty) =>
{
    await signInManager.SignOutAsync();
    return Results.Ok();
});

// Rotas da API
app.SubjectsRoutes();
app.ProfilesRoutes();
app.VideosRoutes();
app.CommentsRoutes();
app.CommentAnswersRoutes();
app.NotesRoutes();
app.SettingsRoutes();
app.PlansRoutes();
app.ContractsRoutes();
app.SupportsRoutes();
app.SupportAnswersRoutes();
app.QuestionsRoutes();
app.QuestionAnswersRoutes();
app.ListsRoutes();

app.UseHttpsRedirection();

app.Run();

// Necessário para o projeto de testes (WebApplicationFactory<Program>) enxergar esta classe
public partial class Program { }
