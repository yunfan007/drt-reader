using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Prt.Tools.LicenseGen;

/// <summary>签发结果。</summary>
internal sealed record GenerateResult(string Code, string Summary);
