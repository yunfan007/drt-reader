using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Prt.Tools.LicenseGen;

/// <summary>密钥生成结果。</summary>
internal sealed record KeygenResult(string PrivatePath, string PublicPath);
