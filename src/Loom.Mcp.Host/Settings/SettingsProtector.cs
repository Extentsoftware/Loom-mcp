using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Loom.Mcp.Host.Settings;

/// <summary>Encrypts secret settings with an ASP.NET Data Protection key ring kept beside the database, so both live on the same persistent volume.</summary>
public sealed class SettingsProtector(IDataProtector protector)
{
    public const string ApplicationName = "Loom.Mcp";

    public static SettingsProtector Create(string keyFolder)
    {
        var provider = DataProtectionProvider.Create(new DirectoryInfo(keyFolder), o => o.SetApplicationName(ApplicationName));
        return new SettingsProtector(provider.CreateProtector("Loom.Settings.v1"));
    }

    public string Protect(string plainText) => protector.Protect(plainText);

    /// <summary>Null when the value cannot be read (the key ring was lost). The setting then counts as unset instead of stopping the app.</summary>
    public string? TryUnprotect(string cipherText)
    {
        try
        {
            return protector.Unprotect(cipherText);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
