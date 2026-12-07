namespace MyCourse.Services;

// Onde as fotos ficam guardadas. Hoje é uma pasta do servidor (LocalPhotoStorage).
// Se um dia for para a nuvem (S3, Azure Blob, Cloudinary), cria-se outra classe com a
// mesma interface e troca-se uma linha no Program.cs. As rotas não mudam.
public interface IPhotoStorage
{
    // Salva e devolve o endereço público da foto (ex: /uploads/profiles/abc/123.jpg)
    Task<string> SaveProfilePhotoAsync(Guid userId, Stream content, string extension);

    // Apaga uma foto pelo endereço que foi devolvido pelo Save
    void Delete(string? url);
}

public class LocalPhotoStorage : IPhotoStorage
{
    public const string RequestPath = "/uploads";

    public string Root { get; }

    public LocalPhotoStorage(IConfiguration config, IWebHostEnvironment env)
    {
        // Em produção aponte para um disco persistente: "Storage:UploadsPath" no appsettings
        var configured = config["Storage:UploadsPath"];
        Root = Path.GetFullPath(string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(env.ContentRootPath, "uploads")
            : configured);
        Directory.CreateDirectory(Root);
    }

    public async Task<string> SaveProfilePhotoAsync(Guid userId, Stream content, string extension)
    {
        var folder = Path.Combine(Root, "profiles", userId.ToString("N"));
        Directory.CreateDirectory(folder);

        // Nome novo a cada envio: nunca usamos o nome que veio do cliente
        var fileName = $"{Guid.NewGuid():N}{extension}";
        await using var file = File.Create(Path.Combine(folder, fileName));
        await content.CopyToAsync(file);

        return $"{RequestPath}/profiles/{userId:N}/{fileName}";
    }

    public void Delete(string? url)
    {
        var prefix = RequestPath + "/profiles/";
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith(prefix)) return;

        var relative = url[(RequestPath.Length + 1)..].Replace('/', Path.DirectorySeparatorChar);
        var full = Path.GetFullPath(Path.Combine(Root, relative));

        // Segurança: só apaga dentro da pasta de uploads (barra "../" no endereço)
        if (!full.StartsWith(Root + Path.DirectorySeparatorChar)) return;

        if (File.Exists(full)) File.Delete(full);
    }
}