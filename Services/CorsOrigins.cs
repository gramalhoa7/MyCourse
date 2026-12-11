namespace MyCourse.Services;

// Decide se um site (a "origem" que o navegador manda no cabeçalho Origin) pode chamar a API.
//   exactOrigins: endereços completos permitidos, ex: "http://localhost:5173", "https://meusite.com"
//   hostSuffixes: finais de domínio permitidos (só em https), ex: ".lovable.app" libera
//                 https://qualquer-nome.lovable.app (mas não https://lovable.app.golpe.com)
public static class CorsOrigins
{
    public static bool IsAllowed(string? origin, IEnumerable<string> exactOrigins, IEnumerable<string> hostSuffixes)
    {
        if (string.IsNullOrWhiteSpace(origin)) return false;

        var normalized = origin.Trim().TrimEnd('/');

        if (exactOrigins.Any(o => string.Equals(o.Trim().TrimEnd('/'), normalized, StringComparison.OrdinalIgnoreCase)))
            return true;

        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return false;

        return hostSuffixes.Any(raw =>
        {
            var suffix = raw.Trim();
            if (suffix.Length == 0) return false;
            if (!suffix.StartsWith('.')) suffix = "." + suffix;   // o ponto impede "evillovable.app" de passar

            return uri.Host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);
        });
    }
}
