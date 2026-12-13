using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Tapdeck.App.Platform;

/// <summary>Windows integrity levels. Input can only be sent to windows at the same level or lower (UIPI).</summary>
public enum IntegrityLevel
{
    Unknown = -1,
    Untrusted = 0x0000,
    Low = 0x1000,
    Medium = 0x2000,
    MediumPlus = 0x2100,
    High = 0x3000,
    System = 0x4000,
}

/// <summary>The window that would receive a hotkey right now.</summary>
public sealed record ForegroundTarget(int ProcessId, string ProcessName, IntegrityLevel Integrity, bool InputBlocked);

public static partial class Elevation
{
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint TokenQuery = 0x0008;
    private const int TokenIntegrityLevelClass = 25;

    private static readonly Lazy<IntegrityLevel> Own = new(() => GetIntegrity(Environment.ProcessId));

    public static IntegrityLevel Current => Own.Value;

    /// <summary>True when Tapdeck itself runs as administrator.</summary>
    public static bool IsElevated => Current >= IntegrityLevel.High;

    /// <summary>
    /// Describes the foreground window. SendInput gives no error when UIPI drops the input,
    /// so this is the only way to tell the user why a hotkey did nothing.
    /// </summary>
    public static ForegroundTarget? GetForegroundTarget()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return null;
        }

        _ = GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0)
        {
            return null;
        }

        var integrity = GetIntegrity((int)pid);
        var name = GetProcessName((int)pid);
        // A process we cannot query at all is almost always elevated or protected.
        var blocked = integrity == IntegrityLevel.Unknown ? !IsElevated : integrity > Current;
        return new ForegroundTarget((int)pid, name, integrity, blocked);
    }

    public static IntegrityLevel GetIntegrity(int processId)
    {
        var process = OpenProcess(ProcessQueryLimitedInformation, false, (uint)processId);
        if (process == IntPtr.Zero)
        {
            return IntegrityLevel.Unknown;
        }

        try
        {
            if (!OpenProcessToken(process, TokenQuery, out var token))
            {
                return IntegrityLevel.Unknown;
            }

            try
            {
                return ReadIntegrity(token);
            }
            finally
            {
                CloseHandle(token);
            }
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static IntegrityLevel ReadIntegrity(IntPtr token)
    {
        _ = GetTokenInformation(token, TokenIntegrityLevelClass, IntPtr.Zero, 0, out var size);
        if (size == 0)
        {
            return IntegrityLevel.Unknown;
        }

        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (!GetTokenInformation(token, TokenIntegrityLevelClass, buffer, size, out _))
            {
                return IntegrityLevel.Unknown;
            }

            // TOKEN_MANDATORY_LABEL starts with SID_AND_ATTRIBUTES, whose first field is the SID pointer.
            var sid = Marshal.ReadIntPtr(buffer);
            var count = Marshal.ReadByte(GetSidSubAuthorityCount(sid));
            var rid = Marshal.ReadInt32(GetSidSubAuthority(sid, (uint)(count - 1)));
            return rid switch
            {
                >= 0x4000 => IntegrityLevel.System,
                >= 0x3000 => IntegrityLevel.High,
                >= 0x2100 => IntegrityLevel.MediumPlus,
                >= 0x2000 => IntegrityLevel.Medium,
                >= 0x1000 => IntegrityLevel.Low,
                _ => IntegrityLevel.Untrusted,
            };
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static string GetProcessName(int processId)
    {
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(processId);
            return p.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return $"process {processId}";
        }
    }

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTokenInformation(IntPtr token, int infoClass, IntPtr info, uint length, out uint returnLength);

    [LibraryImport("advapi32.dll")]
    private static partial IntPtr GetSidSubAuthority(IntPtr sid, uint index);

    [LibraryImport("advapi32.dll")]
    private static partial IntPtr GetSidSubAuthorityCount(IntPtr sid);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);
}
