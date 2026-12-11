# Testes da MyCourseAPI

Testes de integração: a API inteira sobe na memória, com um banco SQLite descartável, e cada
teste chama as rotas por HTTP, como o front faria. Não precisa de SQL Server nem da API rodando.

## Como rodar

```bash
cd tests/MyCourseAPI.Tests
dotnet test
```

Só uma classe: `dotnet test --filter "FullyQualifiedName~PlansTests"`
Só um teste: `dotnet test --filter "Name=Admin_creates_a_plan"`
No VS Code, a extensão **C# Dev Kit** mostra os testes na aba "Testing".

## O que tem aqui

| Arquivo | Rotas cobertas |
|---|---|
| `AuthTests` | `/register`, `/login`, `/refresh`, `/manage/info`, `/Logout`, proteção das rotas |
| `ProfileTests` | `Profile` (GET/PUT/PATCH/DELETE), `Profile/Roles`, `Profile/{id}`, `Profiles`, `Profile/Photo`, `Profile/{id}/Reactivate` |
| `SubjectsTests` | `Subjects` |
| `SupportsTests`, `SupportAnswersTests` | `Supports`, `Supports/All`, `Supports/{id}`, `Supports/{id}/Answers` |
| `PlansTests` | `Plans`, `AllPlans` |
| `ContractsTests` | `Contracts`, `Contracts/Mine`, `Contracts/Access`, `Confirm`, `Cancel` |
| `VideosTests` | `Lessons`, `Lessons/{id}`, `Controlpanel/Lessons` |
| `CommentsTests` | `Comments`, `Lessons/{id}/Comments`, respostas aos comentários |
| `NotesTests` | `Notes`, `Notes/Summary`, `Lessons/{id}/Notes` |
| `SettingsTests` | `Settings`, `Settings/Reset` |
| `QuestionsTests` | `Topics`, `Questions`, `Questions/{id}`, `Questions/{id}/Resolution` |
| `QuestionAnswersTests` | `Questions/{id}/Answers`, `Questions/Answers/Mine` |
| `ListsTests` | `Lists`, `Lists/{id}`, `Resolutions`, `Pdf`, `Lists/Custom`, `Lists/Mine` |
| `PagingTests` | Paginação: formato `{ total, page, pageSize, items }`, limites, ordem e filtros das listas paginadas |
| `ExceptionHandlerTests` | A classe `GlobalExceptionHandler` sozinha: 500, 409, 400 e cancelamento, sem vazar detalhes em produção |
| `ErrorHandlingPipelineTests` | O tratamento de erros ligado na API: um erro de verdade vira `ProblemDetails`, e 401/403/404 ganham corpo JSON |

Cada rota tem pelo menos: o caminho feliz, os erros de validação (400), "não existe" (404),
"sem login" (401) e "sem permissão" (403).

## Como os testes funcionam

- `Infrastructure/ApiFactory.cs` sobe a API, troca o SQL Server por SQLite em memória e cria
  o admin (`admin@teste.com`) pelo seeder. Todas as classes compartilham essa mesma API.
- Cada teste cria os próprios usuários e dados com nomes únicos, então um teste não depende de outro.
- `Infrastructure/TestData.cs` tem os atalhos para montar dados (plano, aula, questão, lista, acesso).
- `Infrastructure/HttpExtensions.cs` tem o `.Expect(HttpStatusCode.X)`: se o status vier errado,
  o erro mostra a rota e o corpo da resposta, o que ajuda muito a achar o problema.

## Exemplo para copiar

```csharp
[Fact]
public async Task Student_cannot_create_a_plan()
{
    var student = await _api.NewStudentAsync();

    await student.Client.PostAsJsonAsync("/Plans", new { name = "x" })
        .Expect(HttpStatusCode.Forbidden);
}
```

## Limites

SQLite não é SQL Server. Quase tudo se comporta igual, mas algo que funcione só em um deles
pode passar aqui e falhar em produção (ou o contrário). Os testes não cobrem a ordem aleatória das
listas personalizadas nem o envio real de e-mail.
