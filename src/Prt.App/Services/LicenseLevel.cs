using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Prt.App.Services;

/// <summary>授权等级。等级只做向上兼容：Professional 拥有全部能力。</summary>
public enum LicenseLevel
{
    Free = 0,
    Standard = 1,
    Professional = 2,
}
