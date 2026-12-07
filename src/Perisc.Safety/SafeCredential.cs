using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Perisc.Safety;

/// <summary>
/// 模块四 SRT · 凭据与密钥（CRED）：读私钥 / 生成或导出密钥 / 加解密用户数据。
/// <para><b>本类别未覆盖的方向</b>：读系统凭据存储（CRED-01）、采集口令（CRED-04）、
/// 读其它程序凭据（CRED-06）、平台密钥链（CRED-07）——本程序不使用，理由同上。</para>
/// </summary>
public sealed class SafeCredential
{
    /// <summary>读取私钥文件（CRED-02）。取代直接 <c>File.ReadAllText</c> 读密钥文件。</summary>
    public SafeResult<string> ReadPrivateKey(string path, string? reason = null)
        => SafeExecutor.Run("CRED-02", path, Reason(reason, "读取私钥文件"),
            () => File.ReadAllText(path), MatchMode.Exact);

    /// <summary>读取私钥字节（CRED-02）。</summary>
    public SafeResult<byte[]> ReadPrivateKeyBytes(string path, string? reason = null)
        => SafeExecutor.Run("CRED-02", path, Reason(reason, "读取私钥文件"),
            () => File.ReadAllBytes(path), MatchMode.Exact);

    /// <summary>生成密钥对并导出 PEM 文本（CRED-03）。取代直接 <c>RSA.Create()</c> 后自行导出。</summary>
    public SafeResult<KeyPairExport> GenerateKeyPair(int keySizeInBits = 2048, string? reason = null)
        => SafeExecutor.Run("CRED-03", "rsa:" + keySizeInBits.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Reason(reason, "生成 RSA 密钥对"),
            () =>
            {
                using var rsa = RSA.Create(keySizeInBits);
                return new KeyPairExport(rsa.ExportRSAPublicKeyPem(), rsa.ExportRSAPrivateKeyPem());
            }, MatchMode.Exact);

    /// <summary>加密用户数据（CRED-05）：AES-CBC + 随机 IV，输出「IV‖密文」。</summary>
    public SafeResult<byte[]> EncryptUserData(byte[] plaintext, byte[] key, string? reason = null)
        => SafeExecutor.Run("CRED-05", "user-data:aes", Reason(reason, "加密用户数据"),
            () =>
            {
                using var aes = Aes.Create();
                aes.Key = key;
                aes.GenerateIV();
                using var transform = aes.CreateEncryptor();
                var body = transform.TransformFinalBlock(plaintext, 0, plaintext.Length);
                var output = new byte[aes.IV.Length + body.Length];
                Buffer.BlockCopy(aes.IV, 0, output, 0, aes.IV.Length);
                Buffer.BlockCopy(body, 0, output, aes.IV.Length, body.Length);
                return output;
            }, MatchMode.Exact);

    /// <summary>解密用户数据（CRED-05）：输入需为「IV‖密文」。</summary>
    public SafeResult<byte[]> DecryptUserData(byte[] packed, byte[] key, string? reason = null)
        => SafeExecutor.Run("CRED-05", "user-data:aes", Reason(reason, "解密用户数据"),
            () =>
            {
                using var aes = Aes.Create();
                aes.Key = key;
                var iv = new byte[aes.BlockSize / 8];
                Buffer.BlockCopy(packed, 0, iv, 0, iv.Length);
                aes.IV = iv;
                using var transform = aes.CreateDecryptor();
                return transform.TransformFinalBlock(packed, iv.Length, packed.Length - iv.Length);
            }, MatchMode.Exact);

    private static string Reason(string? reason, string fallback)
        => string.IsNullOrWhiteSpace(reason) ? fallback : reason;
}
