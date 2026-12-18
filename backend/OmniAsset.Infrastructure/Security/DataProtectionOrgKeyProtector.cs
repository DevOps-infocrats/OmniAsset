using Microsoft.AspNetCore.DataProtection;
using OmniAsset.Application.Common;

namespace OmniAsset.Infrastructure.Security;

public class DataProtectionOrgKeyProtector : IOrgKeyProtector
{
    private readonly IDataProtector _protector;

    public DataProtectionOrgKeyProtector(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector("OmniAsset.OrgEnrollmentKey.v1");
    }

    public string Protect(string plaintext) => _protector.Protect(plaintext);
    public string Unprotect(string protectedData) => _protector.Unprotect(protectedData);
}
