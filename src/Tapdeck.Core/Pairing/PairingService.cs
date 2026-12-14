using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tapdeck.Core.Storage;

namespace Tapdeck.Core.Pairing;

/// <summary>A phone that has paired with this PC. Only a hash of its key is stored.</summary>
public sealed record PairedDevice(
    string Id,
    string Name,
    string KeyHash,
    DateTimeOffset PairedAt,
    DateTimeOffset? LastSeenAt = null,
    string? LastAddress = null);

/// <summary>The code in the QR code. Single use, short lived.</summary>
public sealed record PairingCode(string Code, DateTimeOffset ExpiresAt);

public enum PairFailure
{
    None,
    CodeInvalid,
    CodeExpired,
    TooManyDevices,
}

public sealed record PairResult(PairFailure Failure, PairedDevice? Device = null, string? Secret = null)
{
    public bool Success => Failure == PairFailure.None;
}

/// <summary>Issues pairing codes, pairs phones, checks device keys and revokes devices.</summary>
public sealed class PairingService
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);
    public const int MaxDevices = 20;
    public const int MaxNameLength = 40;

    private readonly string _path;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly List<PairedDevice> _devices;
    private PairingCode _code;

    public PairingService(string dataDir, TimeProvider? time = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDir);
        _path = Path.Combine(dataDir, "devices.json");
        _time = time ?? TimeProvider.System;
        _devices = LoadDevices(_path);
        _code = MakeCode();
    }

    public event EventHandler<PairedDevice>? DevicePaired;

    public event EventHandler<PairedDevice>? DeviceRevoked;

    public event EventHandler<PairingCode>? CodeChanged;

    public IReadOnlyList<PairedDevice> Devices
    {
        get
        {
            lock (_gate)
            {
                return _devices.ToList();
            }
        }
    }

    /// <summary>The current code, replaced by a fresh one when it has expired.</summary>
    public PairingCode CurrentCode
    {
        get
        {
            PairingCode? changed = null;
            lock (_gate)
            {
                if (_time.GetUtcNow() >= _code.ExpiresAt)
                {
                    _code = MakeCode();
                    changed = _code;
                }

                var current = _code;
                if (changed is null)
                {
                    return current;
                }
            }

            CodeChanged?.Invoke(this, changed);
            return changed;
        }
    }

    public PairingCode NewCode()
    {
        PairingCode code;
        lock (_gate)
        {
            _code = MakeCode();
            code = _code;
        }

        CodeChanged?.Invoke(this, code);
        return code;
    }

    public PairResult Pair(string? code, string? name, string? address)
    {
        PairedDevice device;
        string secret;
        PairingCode next;
        lock (_gate)
        {
            if (string.IsNullOrEmpty(code) || !FixedEquals(code, _code.Code))
            {
                return new PairResult(PairFailure.CodeInvalid);
            }

            if (_time.GetUtcNow() >= _code.ExpiresAt)
            {
                return new PairResult(PairFailure.CodeExpired);
            }

            if (_devices.Count >= MaxDevices)
            {
                return new PairResult(PairFailure.TooManyDevices);
            }

            secret = RandomToken(32);
            device = new PairedDevice(
                RandomToken(9),
                CleanName(name),
                Hash(secret),
                _time.GetUtcNow(),
                _time.GetUtcNow(),
                address);
            _devices.Add(device);
            SaveLocked();
            _code = MakeCode();
            next = _code;
        }

        DevicePaired?.Invoke(this, device);
        CodeChanged?.Invoke(this, next);
        return new PairResult(PairFailure.None, device, secret);
    }

    /// <summary>Returns the device when the ID and key match, otherwise null.</summary>
    public PairedDevice? Authenticate(string? deviceId, string? secret)
    {
        if (string.IsNullOrEmpty(deviceId) || string.IsNullOrEmpty(secret) || secret.Length > 128)
        {
            return null;
        }

        var hash = Hash(secret);
        lock (_gate)
        {
            var device = _devices.Find(d => d.Id == deviceId);
            return device is not null && FixedEquals(device.KeyHash, hash) ? device : null;
        }
    }

    public void Touch(string deviceId, string? address)
    {
        lock (_gate)
        {
            var i = _devices.FindIndex(d => d.Id == deviceId);
            if (i < 0)
            {
                return;
            }

            _devices[i] = _devices[i] with { LastSeenAt = _time.GetUtcNow(), LastAddress = address };
            SaveLocked();
        }
    }

    public bool Rename(string deviceId, string name)
    {
        lock (_gate)
        {
            var i = _devices.FindIndex(d => d.Id == deviceId);
            if (i < 0)
            {
                return false;
            }

            _devices[i] = _devices[i] with { Name = CleanName(name) };
            SaveLocked();
            return true;
        }
    }

    public bool Revoke(string deviceId)
    {
        PairedDevice? removed;
        lock (_gate)
        {
            removed = _devices.Find(d => d.Id == deviceId);
            if (removed is null)
            {
                return false;
            }

            _devices.Remove(removed);
            SaveLocked();
        }

        DeviceRevoked?.Invoke(this, removed);
        return true;
    }

    public static string CleanName(string? name)
    {
        var cleaned = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (cleaned.Length == 0)
        {
            return "Phone";
        }

        return cleaned.Length <= MaxNameLength ? cleaned : cleaned[..MaxNameLength];
    }

    internal static string Hash(string secret) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static bool FixedEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    private static string RandomToken(int bytes) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private PairingCode MakeCode() => new(RandomToken(16), _time.GetUtcNow() + CodeLifetime);

    private void SaveLocked() =>
        AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(_devices, PairingJsonContext.Default.ListPairedDevice));

    private static List<PairedDevice> LoadDevices(string path)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(path), PairingJsonContext.Default.ListPairedDevice) ?? [];
        }
        catch (JsonException)
        {
            // A broken devices file means phones must pair again. Keep the bad file for inspection.
            File.Copy(path, path + ".corrupt", overwrite: true);
            return [];
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(List<PairedDevice>))]
internal sealed partial class PairingJsonContext : JsonSerializerContext;
