using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace PortalBoxImager.Core.Profiles;

/// <summary>
/// A site as a passphrase-encrypted <c>.pbsite</c> file, to move it to another PC. The envelope is
/// <c>{"format":1,"kdf":"PBKDF2-SHA256","iterations":600000,"salt","nonce","ciphertext","tag"}</c>
/// (base64 fields); the ciphertext is AES-256-GCM over the site JSON with its secrets in clear.
/// </summary>
public static class SiteExport
{
    private const string Kdf = "PBKDF2-SHA256";
    private const int Iterations = 600_000;
    private const int SaltBytes = 16;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private const int KeyBytes = 32;

    public static byte[] Write(SiteProfile site, string passphrase)
    {
        ArgumentException.ThrowIfNullOrEmpty(passphrase);
        var plain = Encoding.UTF8.GetBytes(SiteJson.Write(site, withId: false, "", s => s).ToJsonString());
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagBytes];
        var key = Key(passphrase, salt);
        try
        {
            using var gcm = new AesGcm(key, TagBytes);
            gcm.Encrypt(nonce, plain, cipher, tag);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plain);
        }

        var envelope = new JsonObject
        {
            ["format"] = 1,
            ["kdf"] = Kdf,
            ["iterations"] = Iterations,
            ["salt"] = Convert.ToBase64String(salt),
            ["nonce"] = Convert.ToBase64String(nonce),
            ["ciphertext"] = Convert.ToBase64String(cipher),
            ["tag"] = Convert.ToBase64String(tag),
        };
        return Encoding.UTF8.GetBytes(envelope.ToJsonString());
    }

    /// <summary>
    /// Opens an export as a new site with a fresh id. Every failure (wrong passphrase, a changed
    /// byte, a bad field) is a <see cref="WrongPassphraseException"/>: the tag cannot tell them apart.
    /// </summary>
    public static SiteProfile Read(byte[] file, string passphrase)
    {
        try
        {
            var envelope = JsonRead.Object(JsonNode.Parse(file));
            JsonRead.Format1(envelope);
            if (JsonRead.Str(envelope, "kdf") != Kdf || JsonRead.Long(envelope, "iterations") != Iterations)
            {
                throw new FormatException("unknown key derivation");
            }

            var salt = Base64(envelope, "salt", SaltBytes);
            var nonce = Base64(envelope, "nonce", NonceBytes);
            var tag = Base64(envelope, "tag", TagBytes);
            var cipher = Convert.FromBase64String(JsonRead.Str(envelope, "ciphertext"));
            var plain = new byte[cipher.Length];
            var key = Key(passphrase, salt);
            try
            {
                using var gcm = new AesGcm(key, TagBytes);
                gcm.Decrypt(nonce, cipher, tag, plain);
                return SiteJson.Read(JsonRead.Object(JsonNode.Parse(plain)), Guid.NewGuid().ToString("N"), "", s => s);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
                CryptographicOperations.ZeroMemory(plain);
            }
        }
        catch (Exception e) when (JsonRead.IsDamage(e) || e is CryptographicException)
        {
            throw new WrongPassphraseException(e);
        }
    }

    private static byte[] Key(string passphrase, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(passphrase), salt, Iterations, HashAlgorithmName.SHA256, KeyBytes);

    private static byte[] Base64(JsonObject o, string key, int length)
    {
        var bytes = Convert.FromBase64String(JsonRead.Str(o, key));
        return bytes.Length == length ? bytes : throw new FormatException($"{key}: expected {length} bytes");
    }
}
