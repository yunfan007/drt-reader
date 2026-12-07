using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Perisc.Safety;

/// <summary>
/// 模块四 SRT · 代码执行与反射（CODE）：加载程序集 / 反射非公开成员 / 反序列化。
/// <para><b>本类别未覆盖的方向</b>：动态求值或编译（CODE-01）、脚本注入宿主（CODE-02）、
/// 运行随包脚本（CODE-06）、修改自身映像（CODE-07）——本程序不使用；
/// 且按 1.5 的安全边界，动态代码执行不在本实现提供的能力范围内。</para>
/// </summary>
public sealed class SafeCode
{
    /// <summary>加载程序集（CODE-05）。取代 <c>Assembly.LoadFrom</c> / <c>LoadFile</c>。</summary>
    public SafeResult<System.Reflection.Assembly> LoadAssembly(string path, string? reason = null)
        => SafeExecutor.Run("CODE-05", path, Reason(reason, "加载程序集"),
            () => System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyPath(
                Path.GetFullPath(path)), MatchMode.Exact);

    /// <summary>反射调用非公开成员（CODE-03）。取代 <c>Type.InvokeMember</c> 的非公开路径。</summary>
    public SafeResult<object?> InvokeNonPublic(object instance, string memberName, object?[]? args = null, string? reason = null)
        => SafeExecutor.Run("CODE-03", instance.GetType().FullName + "." + memberName,
            Reason(reason, "反射调用非公开成员 " + memberName),
            () =>
            {
                var type = instance.GetType();
                var method = type.GetMethod(memberName,
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Public);
                if (method is null)
                {
                    throw new MissingMethodException(type.FullName, memberName);
                }
                return method.Invoke(instance, args ?? Array.Empty<object?>());
            }, MatchMode.Exact);

    /// <summary>反序列化不受信文本为对象（CODE-04）：仅接受 JSON，不接受可执行对象图。</summary>
    public SafeResult<T?> DeserializeJson<T>(string json, string? reason = null)
        => SafeExecutor.Run("CODE-04", typeof(T).FullName ?? typeof(T).Name,
            Reason(reason, "反序列化 JSON 为 " + typeof(T).Name),
            () => JsonSerializer.Deserialize<T>(json), MatchMode.Exact);

    private static string Reason(string? reason, string fallback)
        => string.IsNullOrWhiteSpace(reason) ? fallback : reason;
}
