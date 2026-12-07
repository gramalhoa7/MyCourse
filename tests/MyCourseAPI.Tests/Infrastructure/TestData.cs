namespace MyCourseAPI.Tests.Infrastructure;

// Cria os dados que vários testes precisam (plano, aula, questão, lista...).
// Tudo é feito pela própria API, como o front faria, e sempre com nomes únicos.
public static class TestData
{
    public const string Mat = nameof(Matters.Matemática);
    public const string Fis = nameof(Matters.Física);

    // Texto da matéria para usar em URLs (?mat=Matemática)
    public static string Q(Matters matter) => Uri.EscapeDataString(matter.ToString());

    // Nome único, para um teste não esbarrar nos dados de outro (ex: "Plano 3fa85f64")
    public static string Unique(string prefix) => $"{prefix} {Guid.NewGuid().ToString("N")[..8]}";

    // ---------- Chamados ----------

    public static async Task<int> CreateSubjectAsync(this ApiFactory api, string? name = null)
    {
        var admin = await api.AdminAsync();
        var json = await admin.PostAsJsonAsync("/Subjects", new { subject = name ?? Unique("Assunto") })
            .ExpectJson(HttpStatusCode.Created);
        return json.Int("id");
    }

    // ---------- Planos e acesso ----------

    // timeSpanId: 1 Extensivo (365 dias), 2 Intensivo (180), 3 Mensal (30), 4 Vitalício
    public static async Task<int> CreatePlanAsync(this ApiFactory api, decimal price, int timeSpanId, params Matters[] matters)
    {
        var admin = await api.AdminAsync();
        var json = await admin.PostAsJsonAsync("/Plans", new
        {
            name = Unique("Plano"),
            description = "Plano de teste",
            price,
            planTimeSpanId = timeSpanId,
            matters = matters.Select(m => m.ToString()).ToArray()
        }).ExpectJson();
        return json.Int("id");
    }

    // Dá acesso às matérias: cria um plano GRÁTIS (ativa na hora) e o aluno "compra" ele
    public static async Task GrantAccessAsync(this ApiFactory api, TestUser student, params Matters[] matters)
    {
        var planId = await api.CreatePlanAsync(0m, 3, matters);
        await student.Client.PostAsJsonAsync("/Contracts", new { planId }).Expect(HttpStatusCode.OK);
    }

    // ---------- Aulas ----------

    // Primeiro assunto (tópico) que existe na matéria. Os Ids vêm dos dados iniciais do banco.
    public static async Task<int> TopicIdAsync(this ApiFactory api, Matters matter)
    {
        var branches = await api.Anonymous().GetAsync($"/Topics?matter={Q(matter)}").ExpectJson();

        foreach (var branch in branches.Items())
        {
            var topics = branch.GetProperty("topics").Items();
            if (topics.Count > 0) return topics[0].Int("id");
        }
        throw new InvalidOperationException($"Nenhum assunto cadastrado para {matter}.");
    }

    public static async Task<Guid> CreateLessonAsync(this ApiFactory api, int topicId, string? title = null)
    {
        var admin = await api.AdminAsync();
        var json = await admin.PostAsJsonAsync("/Controlpanel/Lessons", new
        {
            title = title ?? Unique("Aula"),
            description = "Aula de teste",
            url = "https://exemplo.com/video",
            topicId
        }).ExpectJson();
        return json.GuidOf("id");
    }

    // ---------- Questões e listas ----------

    // Questão com alternativas A, B e C (só a "correct" vale) ou discursiva (written = true)
    public static async Task<int> CreateQuestionAsync(this ApiFactory api, int topicId, char correct = 'B', bool written = false)
    {
        var admin = await api.AdminAsync();

        var alternatives = written
            ? Array.Empty<object>()
            : new[] { 'A', 'B', 'C' }
                .Select(letter => (object)new { letter, content = $"Alternativa {letter}", isCorrect = letter == correct })
                .ToArray();

        var json = await admin.PostAsJsonAsync("/Questions", new
        {
            content = Unique("Questão"),
            topicId,
            difficulty = "Fácil",
            resolutionText = "Resolução em texto",
            resolutionVideoUrl = "https://exemplo.com/resolucao",
            alternatives
        }).ExpectJson();
        return json.Int("id");
    }

    public static async Task<int> CreateListAsync(this ApiFactory api, Matters matter, IEnumerable<int> questionIds,
        Objectives[]? objectives = null, bool preList = false)
    {
        var admin = await api.AdminAsync();
        var json = await admin.PostAsJsonAsync("/Lists", new
        {
            title = Unique("Lista"),
            description = "Lista de teste",
            matter = matter.ToString(),
            preList,
            objectives = (objectives ?? Array.Empty<Objectives>()).Select(o => o.ToString()).ToArray(),
            questionIds = questionIds.ToArray()
        }).ExpectJson();
        return json.Int("id");
    }

    // ---------- Arquivos ----------

    // Os primeiros bytes de um PNG de verdade (a API só olha a "assinatura" do arquivo)
    public static byte[] PngBytes(int size = 64)
    {
        var bytes = new byte[Math.Max(size, 16)];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        return bytes;
    }

    public static MultipartFormDataContent FileForm(byte[] bytes, string fileName, string contentType)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        return new MultipartFormDataContent { { file, "file", fileName } };
    }
}
