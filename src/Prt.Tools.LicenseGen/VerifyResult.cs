using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Prt.Tools.LicenseGen;

/// <summary>校验结果。</summary>
internal sealed record VerifyResult(bool Ok, string Detail);
