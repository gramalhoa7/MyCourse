using MyCourse.Services;

namespace MyCourseAPI.Tests.Tests;

// A regra que decide quais sites podem chamar a API (sem subir a API)
public class CorsOriginsTests
{
    private static readonly string[] Exact = { "http://localhost:5173", "https://meusite.com" };
    private static readonly string[] Suffixes = { ".lovable.app" };

    [Theory]
    [InlineData("http://localhost:5173")]
    [InlineData("http://localhost:5173/")]          // barra no final é ignorada
    [InlineData("HTTPS://MEUSITE.COM")]             // maiúsculas não importam
    [InlineData("https://meu-app.lovable.app")]
    [InlineData("https://preview--meu-app.lovable.app")]
    [InlineData("https://a.b.lovable.app")]
    public void Allowed_origins(string origin)
    {
        Assert.True(CorsOrigins.IsAllowed(origin, Exact, Suffixes));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("isso não é um endereço")]
    [InlineData("http://localhost:3000")]           // porta diferente
    [InlineData("https://www.meusite.com")]         // subdomínio não listado
    [InlineData("http://meusite.com")]              // protocolo diferente
    [InlineData("http://meu-app.lovable.app")]      // sufixo só vale em https
    [InlineData("https://lovable.app")]             // o domínio puro não é um app
    [InlineData("https://evillovable.app")]         // termina igual, mas não é subdomínio
    [InlineData("https://lovable.app.golpe.com")]   // o sufixo está no meio, não no fim
    [InlineData("https://site-malicioso.com")]
    public void Rejected_origins(string? origin)
    {
        Assert.False(CorsOrigins.IsAllowed(origin, Exact, Suffixes));
    }

    [Fact]
    public void A_suffix_without_the_leading_dot_still_requires_a_subdomain()
    {
        Assert.True(CorsOrigins.IsAllowed("https://meu-app.lovable.app", Array.Empty<string>(), new[] { "lovable.app" }));
        Assert.False(CorsOrigins.IsAllowed("https://evillovable.app", Array.Empty<string>(), new[] { "lovable.app" }));
    }

    [Fact]
    public void Nothing_is_allowed_when_the_lists_are_empty()
    {
        Assert.False(CorsOrigins.IsAllowed("http://localhost:5173", Array.Empty<string>(), Array.Empty<string>()));
        Assert.False(CorsOrigins.IsAllowed("https://meu-app.lovable.app", Array.Empty<string>(), new[] { "" }));
    }
}
