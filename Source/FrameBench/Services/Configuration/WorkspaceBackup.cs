using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using FrameBench.Models;

namespace FrameBench.Services;

/// <summary>개인 데모의 구역·프리셋을 암호화 파일에 저장하고 복원한다.</summary>
internal static class WorkspaceBackup
{
    private static readonly byte[] Magic = "FBCK1"u8.ToArray();
    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int MaxFileSize = 8 * 1024 * 1024;
    private const int Iterations = 210_000;

    /// <summary>암호에서 키를 파생하고 현재 설정을 인증 암호화하여 파일로 저장한다.</summary>
    public static void Export(string path, string password, WorkspaceState state)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] nonce = RandomNumberGenerator.GetBytes(NonceSize);
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(state);
        if (plain.Length + Magic.Length + SaltSize + NonceSize + TagSize > MaxFileSize)
        {
            throw new InvalidDataException("설정 백업 크기가 한도를 초과했습니다.");
        }

        byte[] cipher = new byte[plain.Length];
        byte[] tag = new byte[TagSize];
        byte[] key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, plain, cipher, tag, Magic);
            string staged = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(staged, FileMode.CreateNew))
                {
                    stream.Write(Magic);
                    stream.Write(salt);
                    stream.Write(nonce);
                    stream.Write(tag);
                    stream.Write(cipher);
                }

                File.Move(staged, path, overwrite: true);
            }
            finally
            {
                File.Delete(staged);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <summary>백업 형식과 인증 태그를 검증한 뒤 구역·프리셋을 읽는다.</summary>
    public static WorkspaceState Import(string path, string password)
    {
        using var stream = File.OpenRead(path);
        int headerSize = Magic.Length + SaltSize + NonceSize + TagSize;
        if (stream.Length <= headerSize || stream.Length > MaxFileSize)
        {
            throw new InvalidDataException("파일 크기가 지원 범위를 벗어났습니다.");
        }

        byte[] data = new byte[(int)stream.Length];
        stream.ReadExactly(data);
        if (!data.AsSpan(0, Magic.Length).SequenceEqual(Magic))
        {
            throw new InvalidDataException("지원하는 개인 데모 백업 형식이 아닙니다.");
        }

        var salt = data.AsSpan(Magic.Length, SaltSize);
        var nonce = data.AsSpan(Magic.Length + SaltSize, NonceSize);
        var tag = data.AsSpan(Magic.Length + SaltSize + NonceSize, TagSize);
        byte[] plain = new byte[data.Length - headerSize];
        byte[] key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, data.AsSpan(headerSize), tag, plain, Magic);
            return JsonSerializer.Deserialize<WorkspaceState>(plain)
                   ?? throw new InvalidDataException("백업에 읽을 설정이 없습니다.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plain);
        }
    }
}