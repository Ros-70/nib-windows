using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Nib;

/// <summary>
/// Keeps locked notebooks unreadable without the one password. Pages are encrypted with a random key (AES-256-GCM); that
/// key is itself stored encrypted with a key made from the password (PBKDF2). The password is never stored, so a forgotten
/// password cannot be recovered. The file is the same as on Android.
/// </summary>
public sealed class Vault(string file)
{
    private const int Rounds = 300_000;
    private volatile byte[]? key;

    public bool Exists => File.Exists(file);
    public bool IsOpen => key != null;
    public void Close() => key = null;

    /// <summary>Slow on purpose: call from a background thread.</summary>
    public void Create(string password)
    {
        if (Exists) throw new InvalidOperationException("A password is already set");
        var fresh = RandomNumberGenerator.GetBytes(32);
        Store(password, fresh);
        key = fresh;
    }

    /// <summary>False if the password is wrong.</summary>
    public bool Open(string password)
    {
        if (Unwrap(password) is not { } raw) return false;
        key = raw;
        return true;
    }

    /// <summary>False if the current password is wrong.</summary>
    public bool ChangePassword(string current, string next)
    {
        if (Unwrap(current) is not { } raw) return false;
        Store(next, raw);
        return true;
    }

    private byte[]? Unwrap(string password)
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(file));
        var root = json.RootElement;
        var outer = Derive(password, Convert.FromBase64String(root.GetProperty("salt").GetString()!), root.GetProperty("rounds").GetInt32());
        try { return Decrypt(outer, Convert.FromBase64String(root.GetProperty("key").GetString()!)); }
        catch (CryptographicException) { return null; }
    }

    private void Store(string password, byte[] raw)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        SafeFile.Write(file, JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
        {
            ["salt"] = Convert.ToBase64String(salt), ["rounds"] = Rounds, ["key"] = Convert.ToBase64String(Encrypt(Derive(password, salt, Rounds), raw))
        }));
    }

    private static byte[] Derive(string password, byte[] salt, int rounds) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, rounds, HashAlgorithmName.SHA256, 32);

    public byte[] Encrypt(byte[] plain) => Encrypt(key ?? throw new InvalidOperationException("Locked"), plain);
    public byte[] Decrypt(ReadOnlySpan<byte> secret) => Decrypt(key ?? throw new InvalidOperationException("Locked"), secret);

    // A 12-byte start value, the encrypted bytes, then a 16-byte seal.
    private static byte[] Encrypt(byte[] with, byte[] plain)
    {
        var made = new byte[12 + plain.Length + 16];
        RandomNumberGenerator.Fill(made.AsSpan(0, 12));
        using var aes = new AesGcm(with, 16);
        aes.Encrypt(made.AsSpan(0, 12), plain, made.AsSpan(12, plain.Length), made.AsSpan(12 + plain.Length));
        return made;
    }

    private static byte[] Decrypt(byte[] with, ReadOnlySpan<byte> secret)
    {
        if (secret.Length < 28) throw new CryptographicException("too short");
        var plain = new byte[secret.Length - 28];
        using var aes = new AesGcm(with, 16);
        aes.Decrypt(secret[..12], secret[12..^16], secret[^16..], plain);
        return plain;
    }
}

public static class SafeFile
{
    /// <summary>Writes a file completely, or not at all: a power cut never leaves half a page.</summary>
    public static void Write(string path, byte[] data)
    {
        var fresh = path + ".new";
        using (var s = new FileStream(fresh, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            s.Write(data);
            s.Flush(true);
        }
        File.Move(fresh, path, true);
    }
}
