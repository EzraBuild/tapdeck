using Tapdeck.Core.Pairing;

namespace Tapdeck.Tests;

public class PairingServiceTests
{
    [Fact]
    public void Pairs_with_the_current_code_and_authenticates_with_the_returned_key()
    {
        using var dir = new TempDir();
        var pairing = new PairingService(dir.Path, new ManualTime());
        PairedDevice? notified = null;
        pairing.DevicePaired += (_, d) => notified = d;

        var result = pairing.Pair(pairing.CurrentCode.Code, "iPhone · Safari", "192.168.1.20");

        Assert.True(result.Success);
        Assert.Equal("iPhone · Safari", result.Device!.Name);
        Assert.Same(result.Device, notified);
        Assert.NotNull(pairing.Authenticate(result.Device.Id, result.Secret));
        Assert.Null(pairing.Authenticate(result.Device.Id, result.Secret + "x"));
        Assert.Null(pairing.Authenticate("nope", result.Secret));
    }

    [Fact]
    public void Codes_are_single_use()
    {
        using var dir = new TempDir();
        var pairing = new PairingService(dir.Path, new ManualTime());
        var code = pairing.CurrentCode.Code;

        Assert.True(pairing.Pair(code, "A", null).Success);
        Assert.Equal(PairFailure.CodeInvalid, pairing.Pair(code, "B", null).Failure);
        Assert.NotEqual(code, pairing.CurrentCode.Code);
    }

    [Fact]
    public void Codes_expire_after_ten_minutes()
    {
        using var dir = new TempDir();
        var time = new ManualTime();
        var pairing = new PairingService(dir.Path, time);
        var current = pairing.CurrentCode.Code;

        time.Advance(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(1));

        var result = pairing.Pair(current, "Late", null);
        Assert.Equal(PairFailure.CodeExpired, result.Failure);
        Assert.NotEqual(current, pairing.CurrentCode.Code);
    }

    [Fact]
    public void Revoked_devices_cannot_authenticate_and_raise_an_event()
    {
        using var dir = new TempDir();
        var pairing = new PairingService(dir.Path, new ManualTime());
        var result = pairing.Pair(pairing.CurrentCode.Code, "Pixel", null);
        string? revoked = null;
        pairing.DeviceRevoked += (_, d) => revoked = d.Id;

        Assert.True(pairing.Revoke(result.Device!.Id));

        Assert.Equal(result.Device.Id, revoked);
        Assert.Null(pairing.Authenticate(result.Device.Id, result.Secret));
        Assert.False(pairing.Revoke(result.Device.Id));
    }

    [Fact]
    public void Devices_survive_a_restart_and_only_the_key_hash_is_stored()
    {
        using var dir = new TempDir();
        var first = new PairingService(dir.Path, new ManualTime());
        var result = first.Pair(first.CurrentCode.Code, "Old Android", "10.0.0.9");

        var second = new PairingService(dir.Path, new ManualTime());

        Assert.NotNull(second.Authenticate(result.Device!.Id, result.Secret));
        var file = File.ReadAllText(Path.Combine(dir.Path, "devices.json"));
        Assert.DoesNotContain(result.Secret!, file, StringComparison.Ordinal);
    }

    [Fact]
    public void A_corrupt_devices_file_is_kept_aside_and_phones_pair_again()
    {
        using var dir = new TempDir();
        File.WriteAllText(Path.Combine(dir.Path, "devices.json"), "{ not json");

        var pairing = new PairingService(dir.Path, new ManualTime());

        Assert.Empty(pairing.Devices);
        Assert.True(File.Exists(Path.Combine(dir.Path, "devices.json.corrupt")));
    }

    [Theory]
    [InlineData(null, "Phone")]
    [InlineData("   ", "Phone")]
    [InlineData("iPhone\u0000\u0007 · Safari", "iPhone · Safari")]
    [InlineData("A very long phone name that goes on and on and on forever", "A very long phone name that goes on and ")]
    public void Cleans_device_names(string? input, string expected)
    {
        Assert.Equal(expected, PairingService.CleanName(input));
    }
}
