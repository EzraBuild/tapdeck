namespace Tapdeck.Core.Storage;

/// <summary>Encrypts secrets (the OBS password) at rest. On Windows: DPAPI, tied to the user's account.</summary>
public interface ISecretStore
{
    string Protect(string secret);

    /// <summary>Null when the value can't be decrypted (copied from another PC or user).</summary>
    string? Unprotect(string protectedValue);
}
