namespace OmniAsset.Domain.Enums;

public enum WallpaperStyle
{
    Fill = 1,
    Fit = 2,
    Stretch = 3,
    Center = 4,
    Span = 5
}

public enum ConfigurationRuleType
{
    Wallpaper = 1,
    ScreenLock = 2
}

public enum ConfigurationTargetType
{
    AllTenantDevices = 1,
    Department = 2,
    IndividualDevice = 3
}

public enum WallpaperApplyStatus
{
    NotConfigured = 0,
    Pending = 1,
    Downloaded = 2,
    Applied = 3,
    Failed = 4,
    Unsupported = 5,
    ConflictDetected = 6,
    Reset = 7
}

public enum ScreenLockApplyStatus
{
    NotConfigured = 0,
    Pending = 1,
    Applied = 2,
    Failed = 3,
    ConflictDetected = 4,
    Reset = 5
}
