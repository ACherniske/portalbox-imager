namespace PortalBoxImager.Core.Profiles;

/// <summary>Encrypts a secret for storage on this PC and decrypts it again.</summary>
public interface ISecretProtector
{
    /// <summary>Returns <paramref name="plain"/> encrypted, as base64.</summary>
    string Protect(string plain);

    /// <summary>Reverses <see cref="Protect"/>; throws when the blob cannot be decrypted here.</summary>
    string Unprotect(string protectedBase64);
}
