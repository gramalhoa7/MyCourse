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

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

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
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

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

// Autenticação explícita, para o ActiveUserMiddleware entrar logo depois dela
app.UseAuthentication();
app.UseActiveUserCheck();
app.UseAuthorization();

app.MapIdentityApi<Users>();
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
