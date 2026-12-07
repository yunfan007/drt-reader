using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Perisc.Safety;

/// <summary>密钥导出结果（PEM 文本）；属性对外只读。</summary>
public sealed class KeyPairExport
{
    public KeyPairExport(string publicKeyPem, string privateKeyPem)
    {
        PublicKeyPem = publicKeyPem;
        PrivateKeyPem = privateKeyPem;
    }

    /// <summary>公钥 PEM。</summary>
    public string PublicKeyPem { get; internal set; }

    /// <summary>私钥 PEM。</summary>
    public string PrivateKeyPem { get; internal set; }
}
