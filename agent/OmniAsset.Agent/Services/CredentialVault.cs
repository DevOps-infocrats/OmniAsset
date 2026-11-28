using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Security.AccessControl;
using System.Security.Principal;
using OmniAsset.Agent.Models;

namespace OmniAsset.Agent.Services;

public class CredentialVault
{
    private readonly string _vaultPath;
    private readonly string _vaultDirectory;

    public CredentialVault()
    {
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (string.IsNullOrEmpty(programData))
            throw new InvalidOperationException("The Windows ProgramData directory is unavailable.");

        _vaultDirectory = Path.Combine(programData, "OmniAsset");
        Directory.CreateDirectory(_vaultDirectory);
        _vaultPath = Path.Combine(_vaultDirectory, "agent_vault.dat");
    }

    public bool HasCredentials() => File.Exists(_vaultPath);

    public void SaveCredentials(AgentCredentials credentials)
    {
        var json = JsonSerializer.Serialize(credentials, new JsonSerializerOptions { WriteIndented = true });
        var plainBytes = Encoding.UTF8.GetBytes(json);

        var encryptedBytes = ProtectedData.Protect(plainBytes, null, DataProtectionScope.LocalMachine);
        RestrictVaultDirectoryAccess();

        var temporaryPath = _vaultPath + ".tmp";
        File.WriteAllBytes(temporaryPath, encryptedBytes);
        File.Move(temporaryPath, _vaultPath, overwrite: true);
    }

    public AgentCredentials? LoadCredentials()
    {
        if (!File.Exists(_vaultPath)) return null;

        try
        {
            var encryptedBytes = File.ReadAllBytes(_vaultPath);
            var plainBytes = ProtectedData.Unprotect(encryptedBytes, null, DataProtectionScope.LocalMachine);

            var json = Encoding.UTF8.GetString(plainBytes);
            return JsonSerializer.Deserialize<AgentCredentials>(json)
                ?? throw new InvalidDataException("Agent credential vault contains no credentials.");
        }
        catch (CryptographicException ex)
        {
            throw new InvalidDataException("Agent credential vault cannot be decrypted. Re-enroll this endpoint.", ex);
        }
    }

    public void ClearCredentials()
    {
        if (File.Exists(_vaultPath))
        {
            File.Delete(_vaultPath);
        }
    }

    private void RestrictVaultDirectoryAccess()
    {
        var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var localSystem = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.SetOwner(administrators);
        security.AddAccessRule(new FileSystemAccessRule(
            administrators,
            FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(
            localSystem,
            FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));

        new DirectoryInfo(_vaultDirectory).SetAccessControl(security);
    }
}
