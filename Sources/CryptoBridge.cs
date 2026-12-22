using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AuroraPlayer.Sources;

/// <summary>
/// 音源脚本常用加解密工具的 C# 实现，供 lx.utils.crypto / zlib 桥接。
/// 覆盖社区脚本主流用法（网易云的 AES-CBC、md5、随机字节等）。
/// </summary>
internal static class CryptoBridge
{
    internal static string Md5(string value)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    internal static string RandomBytes(int size)
    {
        var bytes = RandomNumberGenerator.GetBytes(Math.Clamp(size, 1, 1024));
        return Convert.ToBase64String(bytes);
    }

    /// <summary>
    /// payload: { data: base64, mode: "aes-128-cbc", key: string, iv: string }
    /// 返回 base64。key/iv 按 UTF8 字节，长度对齐到密钥长度（截断或补零）。
    /// </summary>
    internal static string Aes(string payload, bool decrypt)
    {
        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;

        var data = Convert.FromBase64String(root.TryGetProperty("data", out var d) ? d.GetString() ?? "" : "");
        var mode = root.TryGetProperty("mode", out var m) ? m.GetString() ?? "aes-128-cbc" : "aes-128-cbc";
        var keyStr = root.TryGetProperty("key", out var k) ? k.GetString() ?? "" : "";
        var ivStr = root.TryGetProperty("iv", out var i) ? i.GetString() ?? "" : "";

        var keySize = mode switch
        {
            var s when s.Contains("256", StringComparison.Ordinal) => 32,
            var s when s.Contains("192", StringComparison.Ordinal) => 24,
            _ => 16
        };

        var key = AlignBytes(keyStr, keySize);
        var iv = AlignBytes(ivStr, 16);

        using var aes = Aes.Create();
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        aes.Key = key;
        aes.IV = iv;

        using var transform = decrypt ? aes.CreateDecryptor() : aes.CreateEncryptor();
        var result = transform.TransformFinalBlock(data, 0, data.Length);
        return Convert.ToBase64String(result);
    }

    /// <summary>
    /// 网易云风格的 RSA 加密：payload { data: base64, key: base64 的 DER 公钥 }。
    /// 采用 RSA/ECB/PKCS1Padding。注意：若脚本用的是 netease 反转拼接技巧，
    /// 需要在脚本侧自行处理 order 倒序（本桥只做标准加密）。
    /// </summary>
    internal static string RsaEncrypt(string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;
        var data = Convert.FromBase64String(root.TryGetProperty("data", out var d) ? d.GetString() ?? "" : "");
        var keyB64 = root.TryGetProperty("key", out var k) ? k.GetString() ?? "" : "";
        var keyDer = Convert.FromBase64String(keyB64);

        using var rsa = RSA.Create();
        rsa.ImportSubjectPublicKeyInfo(keyDer, out _);
        var encrypted = rsa.Encrypt(data, RSAEncryptionPadding.Pkcs1);
        return Convert.ToBase64String(encrypted);
    }

    /// <summary>raw deflate 解压（zlib.inflateRaw），入参 base64，返回 base64。</summary>
    internal static string InflateRaw(string base64)
    {
        var data = Convert.FromBase64String(base64);
        using var input = new MemoryStream(data);
        using var deflate = new DeflateStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        deflate.CopyTo(output);
        return Convert.ToBase64String(output.ToArray());
    }

    private static byte[] AlignBytes(string text, int size)
    {
        var source = Encoding.UTF8.GetBytes(text);
        var result = new byte[size];
        Array.Copy(source, result, Math.Min(source.Length, size));
        return result;
    }
}
