using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyCourse.Data;
using MyCourse.Services;

namespace MyCourseAPI.Tests.Infrastructure;

// Sobe a API inteira na memória, com um banco SQLite descartável.
// Uma única instância é compartilhada por todos os testes (ver ApiCollection),
// por isso cada teste cria os próprios usuários e dados, sem depender dos outros.
public class ApiFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@teste.com";
    public const string AdminPassword = "Admin@12345";
    public const string DefaultPassword = "Senha@123";

    // Origens que o CORS aceita nos testes (ver CorsTests)
    public const string AllowedOrigin = "http://localhost:5173";
    public const string AllowedSuffix = ".lovable.app";

    private readonly SqliteConnection _connection;
    private readonly string _uploadsPath;
    private HttpClient? _admin;

    public ApiFactory()
    {
        _uploadsPath = Path.Combine(Path.GetTempPath(), "mycourse-tests-" + Guid.NewGuid().ToString("N"));

        // Variáveis de ambiente são lidas pela API logo no início (Program.cs)
        Environment.SetEnvironmentVariable("Testing__CreateDatabase", "true");
        Environment.SetEnvironmentVariable("Seed__AdminEmail", AdminEmail);
        Environment.SetEnvironmentVariable("Seed__AdminPassword", AdminPassword);
        Environment.SetEnvironmentVariable("Storage__UploadsPath", _uploadsPath);
        // Os testes fazem centenas de chamadas seguidas com o mesmo usuário: sem isto tomariam 429 do rate limiting
        Environment.SetEnvironmentVariable("RateLimiting__Enabled", "false");
        Environment.SetEnvironmentVariable("Cors__AllowedOrigins__0", AllowedOrigin);
        Environment.SetEnvironmentVariable("Cors__AllowedOriginSuffixes__0", AllowedSuffix);

        // O banco em memória some quando a conexão fecha, então ela fica aberta até o fim
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureServices(services =>
        {
            // Tira a configuração do SQL Server e coloca o SQLite no lugar
            var toRemove = services.Where(d =>
                    d.ServiceType == typeof(DbContextOptions<DBContext>) ||
                    d.ServiceType == typeof(DbContextOptions) ||
                    (d.ServiceType.IsGenericType &&
                     d.ServiceType.GenericTypeArguments.Contains(typeof(DBContext)) &&
                     d.ServiceType.Name.StartsWith("IDbContextOptionsConfiguration")))
                .ToList();

            foreach (var descriptor in toRemove)
                services.Remove(descriptor);

            services.AddDbContext<DBContext>(options => options.UseSqlite(_connection));

            // Permite que os testes façam o armazenamento de fotos falhar (ver FaultInjection.cs)
            services.AddSingleton<FaultInjector>();
            services.RemoveAll<IPhotoStorage>();
            services.AddSingleton<IPhotoStorage>(sp =>
                new FaultyPhotoStorage(sp.GetRequiredService<LocalPhotoStorage>(), sp.GetRequiredService<FaultInjector>()));
        });
    }

    // Chave para provocar falhas de propósito nos testes
    public FaultInjector Faults => Services.GetRequiredService<FaultInjector>();

    // ---------- Clientes HTTP ----------

    private HttpClient CreateApiClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = false
    });

    // Sem login
    public HttpClient Anonymous() => CreateApiClient();

    // Cliente já logado: manda o token em todas as chamadas
    public async Task<HttpClient> LoginAsync(string email, string password)
    {
        var json = await LoginRawAsync(email, password);

        var client = CreateApiClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", json.GetProperty("accessToken").GetString());
        return client;
    }

    // Resposta completa do /login (accessToken e refreshToken)
    public async Task<JsonElement> LoginRawAsync(string email, string password) =>
        await Anonymous().PostAsJsonAsync("/login", new { email, password }).ExpectJson();

    // Admin criado pela própria API na subida (Seed:AdminEmail). Login feito uma vez só.
    public async Task<HttpClient> AdminAsync() =>
        _admin ??= await LoginAsync(AdminEmail, AdminPassword);

    // ---------- Usuários ----------

    // Cria uma conta nova (e-mail único), dá os papéis pedidos e faz login.
    // Sem papéis = um usuário comum.
    public async Task<TestUser> NewUserAsync(params string[] roles)
    {
        var email = $"user-{Guid.NewGuid():N}@teste.com";

        await Anonymous().PostAsJsonAsync("/register", new { email, password = DefaultPassword })
            .Expect(HttpStatusCode.OK);

        if (roles.Length > 0)
        {
            using var scope = Services.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Users>>();
            var user = await userManager.FindByEmailAsync(email)
                       ?? throw new InvalidOperationException("Usuário recém-criado não encontrado.");

            var result = await userManager.AddToRolesAsync(user, roles);
            if (!result.Succeeded)
                throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
        }

        // O login vem depois dos papéis, porque os papéis ficam gravados dentro do token
        var client = await LoginAsync(email, DefaultPassword);
        var profile = await client.GetAsync("/Profile").ExpectJson();

        return new TestUser(email, Guid.Parse(profile.GetProperty("id").GetString()!), client);
    }

    public Task<TestUser> NewStudentAsync() => NewUserAsync();
    public Task<TestUser> NewStaffAsync() => NewUserAsync(Roles.Staff);
    public Task<TestUser> NewSupportAsync() => NewUserAsync(Roles.Support);

    // Acesso direto ao banco, para preparar situações que a API não permite criar (ex: contrato vencido)
    public async Task WithDbAsync(Func<DBContext, Task> action)
    {
        using var scope = Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<DBContext>());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (!disposing) return;

        _connection.Dispose();
        try { if (Directory.Exists(_uploadsPath)) Directory.Delete(_uploadsPath, recursive: true); }
        catch { /* pasta temporária: se não der para apagar, o sistema limpa depois */ }
    }
}

public sealed record TestUser(string Email, Guid Id, HttpClient Client);
