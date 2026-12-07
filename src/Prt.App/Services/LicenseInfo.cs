using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Prt.App.Services;

/// <summary>一份已通过签名验证的授权信息。</summary>
public sealed class LicenseInfo
{
    public required string Username { get; init; }

    public required string Email { get; init; }

    public required string LevelName { get; init; }

    public required LicenseLevel Level { get; init; }

    /// <summary>到期日（本地时区日期）；null 表示永久授权。</summary>
    public DateTime? ExpiresOn { get; init; }

    /// <summary>签发时间（ISO 文本，形如 <c>2026-09-18T21:30:00</c>）；旧版激活码为 null。</summary>
    public string? IssuedAt { get; init; }

    /// <summary>授权量（可激活设备数）；旧版激活码为 null（不作限制）。</summary>
    public int? Seats { get; init; }

    /// <summary>签发人；旧版激活码为 null。</summary>
    public string? IssuedBy { get; init; }

    /// <summary>签发理由；可为空。</summary>
    public string? Reason { get; init; }

    /// <summary>原始激活码（回存用）。</summary>
    public required string Code { get; init; }

    /// <summary>是否为「带完整签发信息」的新版激活码。</summary>
    public bool HasIssuerInfo => Seats is not null;

    public bool IsPerpetual => ExpiresOn is null;

    public bool IsExpired => !IsPerpetual && ExpiresOn!.Value.Date < AppClock.Today;

    public string ExpiryText => IsPerpetual
        ? Localizer.T("license.expiry.perpetual")
        : Localizer.T("license.expiry.date", ExpiresOn!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    /// <summary>
    /// 界面展示用的授权名：非永久（限时）激活码统一显示为 <b>VIP</b>（附到期日）；
    /// 永久激活码沿用签发等级名（Standard / Professional）。
    /// </summary>
    public string DisplayLevelName => IsPerpetual ? LevelName : "VIP";
}
