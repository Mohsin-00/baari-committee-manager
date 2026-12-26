using System.Security.Cryptography;
using Baari.Domain;

namespace Baari.Infrastructure.Storage;

public sealed record StoredProof(string Name, string ContentType, long Size, string Sha256);

/// <summary>
/// Keeps payment proofs on disk, outside anything the web server serves. The type is read from the
/// file's first bytes, never from its name or what the browser claims.
/// </summary>
public sealed class ProofStorage(string folder)
{
    public const long MaxBytes = 8 * 1024 * 1024;

    public async Task<StoredProof> SaveAsync(Stream content, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxBytes) throw Errors.FileTooLarge();
            buffer.Write(chunk, 0, read);
        }

        var bytes = buffer.GetBuffer().AsMemory(0, (int)buffer.Length);
        var (contentType, extension) = Detect(bytes.Span) ?? throw Errors.FileType();

        Directory.CreateDirectory(folder);
        var name = $"{Guid.CreateVersion7():N}{extension}";
        await File.WriteAllBytesAsync(Path.Combine(folder, name), bytes, ct);
        return new StoredProof(name, contentType, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes.Span)));
    }

    public Stream? OpenRead(string name)
    {
        var path = Path.Combine(folder, Path.GetFileName(name));
        return File.Exists(path) ? File.OpenRead(path) : null;
    }

    public void Delete(string name) => File.Delete(Path.Combine(folder, Path.GetFileName(name)));

    private static (string ContentType, string Extension)? Detect(ReadOnlySpan<byte> bytes) => bytes switch
    {
        [0xFF, 0xD8, 0xFF, ..] => ("image/jpeg", ".jpg"),
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => ("image/png", ".png"),
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..] => ("image/webp", ".webp"),
        [(byte)'%', (byte)'P', (byte)'D', (byte)'F', (byte)'-', ..] => ("application/pdf", ".pdf"),
        _ => null,
    };
}
