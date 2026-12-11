using Xunit.Sdk;

namespace MyCourseAPI.Tests.Infrastructure;

// Atalhos para deixar os testes curtos:
//   await client.GetAsync("/Plans").Expect(HttpStatusCode.OK);
//   var json = await client.GetAsync("/Plans").ExpectJson();
public static class HttpExtensions
{
    // Confere o status. Se estiver errado, o erro mostra a rota e o corpo da resposta.
    public static async Task<HttpResponseMessage> Expect(this Task<HttpResponseMessage> request, HttpStatusCode expected)
    {
        var response = await request;
        if (response.StatusCode == expected) return response;

        var body = await response.Content.ReadAsStringAsync();
        var sent = response.RequestMessage;
        throw new XunitException(
            $"Esperava {(int)expected} ({expected}), mas veio {(int)response.StatusCode} ({response.StatusCode}) " +
            $"em {sent?.Method} {sent?.RequestUri?.PathAndQuery}\n{body}");
    }

    // Só espera a resposta chegar, sem conferir o status (quando o que importa são os cabeçalhos)
    public static async Task<HttpResponseMessage> ReadResponse(this Task<HttpResponseMessage> request) => await request;

    public static async Task<JsonElement> ExpectJson(this Task<HttpResponseMessage> request, HttpStatusCode expected = HttpStatusCode.OK)
        => await (await request.Expect(expected)).ReadJson();

    public static async Task<JsonElement> ReadJson(this Task<HttpResponseMessage> request)
        => await (await request).ReadJson();

    public static async Task<JsonElement> ReadJson(this HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    // Para listas paginadas: percorre todas as páginas (100 por vez) e devolve os itens juntos,
    // como se fosse uma lista só. Assim o teste acha o que criou mesmo com muitos dados no banco.
    public static async Task<JsonElement> GetAllPagesAsync(this HttpClient client, string url)
    {
        var items = new List<JsonElement>();
        var separator = url.Contains('?') ? '&' : '?';

        for (var page = 1; ; page++)
        {
            var json = await client.GetAsync($"{url}{separator}page={page}&pageSize=100").ExpectJson();
            var batch = json.GetProperty("items").Items();
            items.AddRange(batch);

            if (batch.Count == 0 || items.Count >= json.Int("total")) break;
        }

        return JsonSerializer.SerializeToElement(items);
    }

    public static Task<HttpResponseMessage> PatchJsonAsync(this HttpClient client, string url, object body)
        => client.SendAsync(new HttpRequestMessage(HttpMethod.Patch, url) { Content = JsonContent.Create(body) });

    // POST sem corpo (ex: Confirm, Cancel, Reactivate)
    public static Task<HttpResponseMessage> PostEmptyAsync(this HttpClient client, string url)
        => client.PostAsync(url, null);

    // ---------- Ler JSON ----------

    public static bool Has(this JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out _);

    public static bool IsNull(this JsonElement element, string name)
        => element.GetProperty(name).ValueKind == JsonValueKind.Null;

    public static string Str(this JsonElement element, string name) => element.GetProperty(name).GetString()!;
    public static int Int(this JsonElement element, string name) => element.GetProperty(name).GetInt32();
    public static bool Bool(this JsonElement element, string name) => element.GetProperty(name).GetBoolean();
    public static Guid GuidOf(this JsonElement element, string name) => Guid.Parse(element.Str(name));

    public static List<JsonElement> Items(this JsonElement array) => array.EnumerateArray().ToList();

    public static List<string> Strings(this JsonElement array) => array.EnumerateArray().Select(x => x.GetString()!).ToList();

    private static string IdText(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();

    // Acha um item de uma lista pelo Id (número ou Guid) e falha com mensagem clara se não achar
    public static JsonElement ById(this JsonElement array, object id, string property = "id")
    {
        var wanted = id.ToString()!;
        foreach (var item in array.EnumerateArray())
        {
            if (string.Equals(IdText(item.GetProperty(property)), wanted, StringComparison.OrdinalIgnoreCase))
                return item;
        }
        throw new XunitException($"Não achei nenhum item com {property} = {wanted} na lista.");
    }

    public static bool ContainsId(this JsonElement array, object id, string property = "id")
    {
        var wanted = id.ToString()!;
        return array.EnumerateArray().Any(item =>
            string.Equals(IdText(item.GetProperty(property)), wanted, StringComparison.OrdinalIgnoreCase));
    }
}
