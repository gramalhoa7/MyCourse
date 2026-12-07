namespace MyCourseAPI.Tests.Infrastructure;

// Todas as classes de teste usam [Collection("api")] e dividem a MESMA API e o MESMO banco.
// Elas rodam uma de cada vez (o banco em memória é um só), e cada teste cria seus próprios dados.
[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
