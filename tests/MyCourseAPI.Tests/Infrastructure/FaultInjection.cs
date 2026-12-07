using MyCourse.Services;

namespace MyCourseAPI.Tests.Infrastructure;

// Liga e desliga falhas de propósito, para provar que a API responde direito quando algo quebra.
// Sempre desligue no fim do teste (try/finally), porque a API é compartilhada entre os testes.
public class FaultInjector
{
    public bool PhotoStorageThrows { get; set; }
}

// Armazenamento de fotos de verdade, mas que pode ser mandado falhar
public class FaultyPhotoStorage : IPhotoStorage
{
    public const string SecretMessage = "detalhe-secreto-do-armazenamento";

    private readonly IPhotoStorage _inner;
    private readonly FaultInjector _faults;

    public FaultyPhotoStorage(IPhotoStorage inner, FaultInjector faults)
    {
        _inner = inner;
        _faults = faults;
    }

    public Task<string> SaveProfilePhotoAsync(Guid userId, Stream content, string extension)
    {
        if (_faults.PhotoStorageThrows) throw new InvalidOperationException(SecretMessage);
        return _inner.SaveProfilePhotoAsync(userId, content, extension);
    }

    public void Delete(string? url) => _inner.Delete(url);
}
