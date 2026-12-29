namespace OmniAsset.Domain.Enums;

public enum InactivityPolicyMode
{
    Duration = 1,
    CutoffDateTime = 2
}

public enum InactivityLockStatus
{
    Disabled = 0,
    Active = 1,
    Warning = 2,
    LockDue = 3,
    Locked = 4
}
