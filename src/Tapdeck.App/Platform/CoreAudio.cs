using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Tapdeck.Core.Actions;

namespace Tapdeck.App.Platform;

/// <summary>
/// Mute and volume through the Windows Core Audio API (IMMDeviceEnumerator, IAudioEndpointVolume).
/// "Microphone" means every active capture device, so muting is system-wide whatever app is listening.
/// "Speaker" means the default playback device. Change notifications cover changes made anywhere.
/// </summary>
public sealed class CoreAudio : IAudioControl, IDisposable
{
    private static readonly Guid TapdeckContext = new("5b1f3a2e-6c3d-4f0e-9a41-7c2a4f8e9d10");
    private readonly ILogger _log;
    private readonly object _gate = new();
    private readonly IMMDeviceEnumerator _enumerator;
    private readonly DeviceNotifications _deviceNotifications;
    private readonly List<(AudioDevice Device, string Id, IAudioEndpointVolume Volume, VolumeNotifications? Callback)> _watched = [];

    /// <summary>Microphones Tapdeck muted itself. Unmuting restores only these, so a mic you muted on purpose stays muted.</summary>
    private readonly HashSet<string> _mutedByUs = new(StringComparer.Ordinal);
    private bool _disposed;

    public CoreAudio(ILogger log)
    {
        _log = log;
        _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
        _deviceNotifications = new DeviceNotifications(this);
        Check(_enumerator.RegisterEndpointNotificationCallback(_deviceNotifications));
        Rewatch();
    }

    public event EventHandler<AudioDevice>? Changed;

    public bool? GetMuted(AudioDevice device)
    {
        lock (_gate)
        {
            var volumes = Cached(device);
            if (volumes.Count == 0)
            {
                return null;
            }

            // The microphone counts as muted only when every microphone is muted.
            return volumes.All(v => v.GetMute(out var muted) == 0 && muted);
        }
    }

    public ActionResult SetMuted(AudioDevice device, bool muted)
    {
        lock (_gate)
        {
            var endpoints = _watched.Where(w => w.Device == device).ToList();
            if (endpoints.Count == 0)
            {
                return ActionResult.Fail(device == AudioDevice.Microphone ? "No microphone found." : "No speakers found.");
            }

            var context = TapdeckContext;
            var failed = 0;
            if (device == AudioDevice.Microphone && muted)
            {
                foreach (var e in endpoints.Where(e => e.Volume.GetMute(out var m) == 0 && !m))
                {
                    if (e.Volume.SetMute(true, ref context) == 0)
                    {
                        _mutedByUs.Add(e.Id);
                    }
                    else
                    {
                        failed++;
                    }
                }
            }
            else if (device == AudioDevice.Microphone)
            {
                var ours = endpoints.Where(e => _mutedByUs.Contains(e.Id)).ToList();
                foreach (var e in ours.Count > 0 ? ours : endpoints)
                {
                    failed += e.Volume.SetMute(false, ref context) == 0 ? 0 : 1;
                }

                _mutedByUs.Clear();
            }
            else
            {
                failed = endpoints.Count(e => e.Volume.SetMute(muted, ref context) != 0);
            }

            return failed == 0
                ? ActionResult.Success
                : ActionResult.Fail($"Windows refused to change {failed} of {endpoints.Count} devices.");
        }
    }

    public int? GetVolume(AudioDevice device)
    {
        lock (_gate)
        {
            var volume = Cached(device).FirstOrDefault();
            return volume is not null && volume.GetMasterVolumeLevelScalar(out var level) == 0
                ? (int)Math.Round(level * 100)
                : null;
        }
    }

    public ActionResult SetVolume(AudioDevice device, int percent)
    {
        lock (_gate)
        {
            var volumes = Cached(device);
            if (volumes.Count == 0)
            {
                return ActionResult.Fail(device == AudioDevice.Microphone ? "No microphone found." : "No speakers found.");
            }

            var context = TapdeckContext;
            var level = Math.Clamp(percent, 0, 100) / 100f;
            var failed = volumes.Count(v => v.SetMasterVolumeLevelScalar(level, ref context) != 0);
            return failed == 0 ? ActionResult.Success : ActionResult.Fail("Windows refused to change the volume.");
        }
    }

    /// <summary>Per-device mute states for `Tapdeck.exe --diagnose`.</summary>
    public IReadOnlyList<(AudioDevice Device, bool Muted, int Volume)> Describe()
    {
        lock (_gate)
        {
            return _watched.Select(w =>
            {
                w.Volume.GetMute(out var muted);
                w.Volume.GetMasterVolumeLevelScalar(out var level);
                return (w.Device, muted, (int)Math.Round(level * 100));
            }).ToList();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Unwatch();
            _enumerator.UnregisterEndpointNotificationCallback(_deviceNotifications);
            Marshal.ReleaseComObject(_enumerator);
        }
    }

    /// <summary>Devices came or went, or the default changed: listen to the new set.</summary>
    internal void DevicesChanged()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            Rewatch();
        }

        Changed?.Invoke(this, AudioDevice.Microphone);
        Changed?.Invoke(this, AudioDevice.Speaker);
    }

    internal void VolumeChanged(AudioDevice device) => Changed?.Invoke(this, device);

    private List<IAudioEndpointVolume> Cached(AudioDevice device) =>
        _watched.Where(w => w.Device == device).Select(w => w.Volume).ToList();

    private void Rewatch()
    {
        Unwatch();
        foreach (var device in new[] { AudioDevice.Microphone, AudioDevice.Speaker })
        {
            foreach (var (id, volume) in Volumes(device))
            {
                var callback = new VolumeNotifications(this, device);
                _watched.Add((device, id, volume, volume.RegisterControlChangeNotify(callback) == 0 ? callback : null));
            }
        }
    }

    private void Unwatch()
    {
        foreach (var (_, _, volume, callback) in _watched)
        {
            if (callback is not null)
            {
                volume.UnregisterControlChangeNotify(callback);
            }

            Marshal.ReleaseComObject(volume);
        }

        _watched.Clear();
    }

    private List<(string Id, IAudioEndpointVolume Volume)> Volumes(AudioDevice device)
    {
        var result = new List<(string, IAudioEndpointVolume)>();
        try
        {
            if (device == AudioDevice.Speaker)
            {
                if (_enumerator.GetDefaultAudioEndpoint(EDataFlow.Render, ERole.Multimedia, out var speaker) == 0 && speaker is not null)
                {
                    result.Add((IdOf(speaker), Activate(speaker)));
                }

                return result;
            }

            Check(_enumerator.EnumAudioEndpoints(EDataFlow.Capture, DeviceStateActive, out var collection));
            Check(collection.GetCount(out var count));
            for (uint i = 0; i < count; i++)
            {
                if (collection.Item(i, out var mic) == 0)
                {
                    result.Add((IdOf(mic), Activate(mic)));
                }
            }
        }
        catch (COMException ex)
        {
            _log.LogWarning(ex, "Core Audio call failed for {Device}", device);
        }

        return result;
    }

    private static string IdOf(IMMDevice device) => device.GetId(out var id) == 0 ? id : Guid.NewGuid().ToString();

    private static IAudioEndpointVolume Activate(IMMDevice device)
    {
        var iid = typeof(IAudioEndpointVolume).GUID;
        Check(device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out var obj));
        return (IAudioEndpointVolume)obj;
    }

    private static void Check(int hr)
    {
        if (hr != 0)
        {
            Marshal.ThrowExceptionForHR(hr);
        }
    }

    private const uint DeviceStateActive = 0x1;
    private const int ClsCtxAll = 0x17;

    private enum EDataFlow
    {
        Render = 0,
        Capture = 1,
    }

    private enum ERole
    {
        Console = 0,
        Multimedia = 1,
        Communications = 2,
    }

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject
    {
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(EDataFlow dataFlow, uint stateMask, out IMMDeviceCollection devices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice device);

        [PreserveSig]
        int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);

        [PreserveSig]
        int RegisterEndpointNotificationCallback(IMMNotificationClient client);

        [PreserveSig]
        int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
    }

    [ComImport]
    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig]
        int GetCount(out uint count);

        [PreserveSig]
        int Item(uint index, out IMMDevice device);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object endpoint);

        [PreserveSig]
        int OpenPropertyStore(int access, out IntPtr properties);

        [PreserveSig]
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);

        [PreserveSig]
        int GetState(out uint state);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig]
        int RegisterControlChangeNotify(IAudioEndpointVolumeCallback notify);

        [PreserveSig]
        int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback notify);

        [PreserveSig]
        int GetChannelCount(out uint count);

        [PreserveSig]
        int SetMasterVolumeLevel(float levelDb, ref Guid context);

        [PreserveSig]
        int SetMasterVolumeLevelScalar(float level, ref Guid context);

        [PreserveSig]
        int GetMasterVolumeLevel(out float levelDb);

        [PreserveSig]
        int GetMasterVolumeLevelScalar(out float level);

        [PreserveSig]
        int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid context);

        [PreserveSig]
        int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);

        [PreserveSig]
        int GetChannelVolumeLevel(uint channel, out float levelDb);

        [PreserveSig]
        int GetChannelVolumeLevelScalar(uint channel, out float level);

        [PreserveSig]
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);

        [PreserveSig]
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);

        [PreserveSig]
        int GetVolumeStepInfo(out uint step, out uint stepCount);

        [PreserveSig]
        int VolumeStepUp(ref Guid context);

        [PreserveSig]
        int VolumeStepDown(ref Guid context);

        [PreserveSig]
        int QueryHardwareSupport(out uint mask);

        [PreserveSig]
        int GetVolumeRange(out float min, out float max, out float increment);
    }

    [ComImport]
    [Guid("657804FA-D6AD-4496-8A60-352752AF4F89")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolumeCallback
    {
        [PreserveSig]
        int OnNotify(IntPtr data);
    }

    [ComImport]
    [Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMNotificationClient
    {
        [PreserveSig]
        int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, uint state);

        [PreserveSig]
        int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);

        [PreserveSig]
        int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);

        [PreserveSig]
        int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string? id);

        [PreserveSig]
        int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropertyKey key);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PropertyKey
    {
        public Guid FormatId;
        public int PropertyId;
    }

    [ClassInterface(ClassInterfaceType.None)]
    private sealed class VolumeNotifications(CoreAudio owner, AudioDevice device) : IAudioEndpointVolumeCallback
    {
        public int OnNotify(IntPtr data)
        {
            // Called on a Core Audio thread; keep it short and never throw back into Windows.
            ThreadPool.QueueUserWorkItem(_ => owner.VolumeChanged(device));
            return 0;
        }
    }

    [ClassInterface(ClassInterfaceType.None)]
    private sealed class DeviceNotifications(CoreAudio owner) : IMMNotificationClient
    {
        public int OnDeviceStateChanged(string id, uint state) => Queue();

        public int OnDeviceAdded(string id) => Queue();

        public int OnDeviceRemoved(string id) => Queue();

        public int OnDefaultDeviceChanged(int flow, int role, string? id) => Queue();

        public int OnPropertyValueChanged(string id, PropertyKey key) => 0;

        private int Queue()
        {
            // Windows forbids calling back into the enumerator from inside this callback.
            ThreadPool.QueueUserWorkItem(_ => owner.DevicesChanged());
            return 0;
        }
    }
}
