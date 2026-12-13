using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using NetMonitor.Core.Abstractions;

namespace NetMonitor.Platform.Windows;

/// <summary>PID → program adı ve tam yolu. Sonuçlar kısa süreliğine önbelleğe alınır.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsProcessInfoProvider : IProcessInfoProvider
{
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

    private readonly ConcurrentDictionary<int, (string Name, string? Path, DateTime At)> _cache = new();

    public (string Name, string? Path) GetProcessInfo(int processId)
    {
        if (processId == 0) return ("Sistem Boşta", null);
        if (processId == 4) return ("System", null);
        if (_cache.TryGetValue(processId, out var c) && DateTime.UtcNow - c.At < TimeSpan.FromSeconds(30))
            return (c.Name, c.Path);

        string name = $"PID {processId}";
        string? path = null;
        try
        {
            using var p = Process.GetProcessById(processId);
            name = p.ProcessName;
        }
        catch (Exception) { /* işlem kapanmış olabilir */ }

        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (h != IntPtr.Zero)
        {
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                if (QueryFullProcessImageName(h, 0, sb, ref size)) path = sb.ToString();
            }
            finally { CloseHandle(h); }
        }

        _cache[processId] = (name, path, DateTime.UtcNow);
        return (name, path);
    }
}
