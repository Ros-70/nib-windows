using System.Buffers.Binary;

namespace Nib;

/// <summary>Sound of a locked notebook: encrypted in blocks, as on Android. Each block is: size, then the block.</summary>
public static class SealedAudio
{
    private static readonly byte[] Mark = "NIBA"u8.ToArray();
    private const int Block = 256 * 1024;

    public static bool IsSealed(string file)
    {
        using var s = File.OpenRead(file);
        var b = new byte[4];
        return s.ReadAtLeast(b, 4, false) == 4 && b.AsSpan().SequenceEqual(Mark);
    }

    public static void Seal(Stream input, Stream output, Func<byte[], byte[]> encrypt)
    {
        output.Write(Mark);
        var block = new byte[Block];
        var size = new byte[4];
        while (true)
        {
            var n = input.ReadAtLeast(block, Block, false);
            if (n == 0) break;
            var secret = encrypt(block[..n]);
            BinaryPrimitives.WriteInt32BigEndian(size, secret.Length);
            output.Write(size);
            output.Write(secret);
            if (n < Block) break;
        }
    }

    public static void Open(Stream input, Stream output, Func<byte[], byte[]> decrypt)
    {
        var size = new byte[4];
        input.ReadExactly(size);
        while (input.ReadAtLeast(size, 4, false) == 4)
        {
            var n = BinaryPrimitives.ReadInt32BigEndian(size);
            if (n is < 0 or > 2 * Block) throw new InvalidDataException("the recording is damaged");
            var secret = new byte[n];
            input.ReadExactly(secret);
            output.Write(decrypt(secret));
        }
    }

    /// <summary>Encrypts or decrypts a recording where it is.</summary>
    public static void Change(string file, bool locked, Vault vault)
    {
        if (!File.Exists(file) || IsSealed(file) == locked) return;
        var made = file + ".new";
        using (var input = File.OpenRead(file))
        using (var output = File.Create(made))
        {
            if (locked) Seal(input, output, vault.Encrypt); else Open(input, output, b => vault.Decrypt(b));
            output.Flush(true);
        }
        File.Move(made, file, true);
    }
}
