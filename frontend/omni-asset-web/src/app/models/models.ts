export interface UserDto {
  id: string;
  email: string;
  fullName: string;
  phoneNumber?: string | null;
  role?: number;
}

export interface TenantSummaryDto {
  id: string;
  tenantKey: string;
  name: string;
  displayName: string;
  status: number; // 0=Pending, 1=Active, 2=Suspended, 3=Deactivated
  role?: number;
}

export interface LoginResponse {
  accessToken: string;
  refreshToken: string;
  expiresAt: string;
  user: UserDto;
  activeTenant?: TenantSummaryDto;
  availableTenants: TenantSummaryDto[];
}

export interface PlatformLoginResponse {
  accessToken: string;
  refreshToken: string;
  expiresAt: string;
  email: string;
  fullName: string;
  role: number;
}

export interface CreateTenantRequest {
  tenantKey: string;
  name: string;
  displayName: string;
  adminEmail: string;
  adminFullName: string;
  adminPassword: string;
  logoUrl?: string;
  primaryDomain?: string;
  timeZone?: string;
  locale?: string;
  assetTagPrefix?: string;
  heartbeatIntervalSeconds?: number;
}

export interface TenantDetailDto {
  id: string;
  tenantKey: string;
  name: string;
  displayName: string;
  status: number;
  logoUrl?: string;
  primaryDomain?: string;
  timeZone: string;
  locale: string;
  createdAtUtc: string;
  settings: TenantSettingsDto;
  features: FeatureSettingsDto;
  totalDevices: number;
  totalAssets: number;
  totalEmployees: number;
}

export interface TenantSettingsDto {
  assetTagPrefix: string;
  assetIdRegexPattern: string;
  enforceHostnameNormalization: boolean;
  heartbeatIntervalSeconds: number;
  locationPollingIntervalMinutes: number;
  dataRetentionDays: number;
  allowIpGeolocationFallback: boolean;
  notifyOnDeviceOffline: boolean;
  primaryContactEmail: string;
}

export interface FeatureSettingsDto {
  enableEndpointMonitoring: boolean;
  enableLocationTracking: boolean;
  enableEmployeeDirectory: boolean;
  enableCsvExport: boolean;
  enableSignalRLiveUpdates: boolean;
}

export interface AssetDto {
  id: string;
  assetId: string;
  normalizedHostname: string;
  assetType: string;
  manufacturer: string;
  model: string;
  serialNumber: string;
  employeeId?: string;
  employeeName?: string;
  employeeCode?: string;
  projectId?: string;
  projectName?: string;
  condition: number;
  status: number; // 1=InStock, 2=Assigned, 3=InMaintenance, 4=Retired, 5=Lost, 6=Disposed
  purchaseDate?: string;
  warrantyExpiry?: string;
  remarks?: string;
  assetSubType?: string;
  configurationSpecification?: string;
  location?: string;
  rackPosition?: string;
  macAddress?: string;
  ipAddress?: string;
  firmwareVersion?: string;
  softwareVersion?: string;
  capacity?: string;
  powerRating?: string;
  partNumber?: string;
  vendor?: string;
  purchaseOrderNumber?: string;
  purchaseCost?: number;
  currency?: string;
  assignmentPending?: boolean;
  returnReported?: boolean;
  returnCondition?: number;
  returnRemarks?: string;
  returnReportedAtUtc?: string;
  deviceId?: string;
  deviceHostname?: string;
  deviceStatus?: number;
}

export interface CreateAssetDto {
  assetId: string;
  assetType: string;
  manufacturer: string;
  model: string;
  serialNumber: string;
  employeeId?: string;
  projectId?: string;
  condition: number;
  status: number;
  purchaseDate?: string;
  warrantyExpiry?: string;
  remarks?: string;
  assetSubType?: string;
  configurationSpecification?: string;
  location?: string;
  rackPosition?: string;
  macAddress?: string;
  ipAddress?: string;
  firmwareVersion?: string;
  softwareVersion?: string;
  capacity?: string;
  powerRating?: string;
  partNumber?: string;
  vendor?: string;
  purchaseOrderNumber?: string;
  purchaseCost?: number;
  currency?: string;
}

export interface UpdateAssetDto extends Omit<CreateAssetDto, 'assetId' | 'employeeId' | 'projectId'> {}

export interface ChangeRequestReceiptDto {
  id: string;
  status: string;
  message: string;
}

export interface ChangeApprovalRequestDto {
  id: string;
  tenantId: string;
  tenantName: string;
  entityType: 'Asset' | 'Employee';
  entityId: string;
  entityDisplayName: string;
  action: 'Edit' | 'Delete';
  status: string;
  requestedByEmail: string;
  requestedAtUtc: string;
  currentDataJson?: string | null;
  proposedChangesJson?: string | null;
}

export interface ReviewChangeRequestDto {
  approve: boolean;
  comment?: string | null;
}

export interface DeletedRecordDto {
  id: string;
  tenantId: string;
  tenantName: string;
  entityType: 'Asset' | 'Employee';
  displayName: string;
  deletedAtUtc?: string | null;
}

export interface AssetAssignmentHistoryDto {
  id: string;
  assetId: string;
  assetTag: string;
  employeeId: string;
  employeeName: string;
  employeeCode: string;
  assignedAtUtc: string;
  returnedAtUtc?: string;
  assignmentAcceptedAtUtc?: string;
  assignmentDeclinedAtUtc?: string;
  returnReportedAtUtc?: string;
  returnCondition?: number;
  returnRemarks?: string;
  assignedByUserName?: string;
  returnedByUserName?: string;
  remarks?: string;
}

export interface EmployeeDto {
  id: string;
  employeeCode: string;
  fullName: string;
  officialEmail: string;
  designation: string;
  departmentId?: string;
  departmentName?: string;
  projectId?: string;
  projectName?: string;
  officeLocation: string;
  status: number;
  phoneNumber?: string | null;
  assignedAssetsCount: number;
  prefix?: string;
  firstName?: string;
  middleName?: string;
  lastName?: string;
  biometricId?: string;
  dateOfBirth?: string | null;
  gender?: string;
  bloodGroup?: string;
  nationality?: string;
  dateOfJoining?: string | null;
  employmentType?: string;
  employmentStatusText?: string;
  company?: string;
  businessUnit?: string;
  subDepartment?: string;
  region?: string;
  branch?: string;
  subBranch?: string;
  jobRole?: string;
  level?: string;
  skillType?: string;
  reportingManagerName?: string;
  functionalManagerName?: string;
  dateOfLeaving?: string | null;
  dateOfResignation?: string | null;
  dateOfSettlement?: string | null;
  dateOfConfirmation?: string | null;
  employeeOtherStatusId?: string;
  otherStatusDate?: string | null;
  otherStatusRemarks?: string;
  isdCode?: string;
  employeeSeparationReason?: string;
  organizationSeparationReason?: string;
  settlementSeparationReason?: string;
  uniquePositionCode?: string;
  originalUniquePositionCode?: string;
  consideredForFutureOpening?: boolean | null;
  blacklistReason?: string;
  blacklistComments?: string;
}

export interface EmployeeCsvImportResult {
  totalProcessed: number;
  successCount: number;
  failureCount: number;
  errors: string[];
}

export interface CreateEmployeeDto {
  employeeCode: string;
  fullName: string;
  officialEmail: string;
  designation: string;
  departmentId?: string;
  projectId?: string;
  officeLocation: string;
  phoneNumber?: string | null;
  prefix?: string;
  firstName?: string;
  middleName?: string;
  lastName?: string;
  biometricId?: string;
  dateOfBirth?: string | null;
  gender?: string;
  bloodGroup?: string;
  nationality?: string;
  dateOfJoining?: string | null;
  employmentType?: string;
  employmentStatusText?: string;
  company?: string;
  businessUnit?: string;
  departmentName?: string;
  subDepartment?: string;
  region?: string;
  branch?: string;
  subBranch?: string;
  jobRole?: string;
  level?: string;
  skillType?: string;
  reportingManagerName?: string;
  functionalManagerName?: string;
  dateOfLeaving?: string | null;
  dateOfResignation?: string | null;
  dateOfSettlement?: string | null;
  dateOfConfirmation?: string | null;
  employeeOtherStatusId?: string;
  otherStatusDate?: string | null;
  otherStatusRemarks?: string;
  isdCode?: string;
  employeeSeparationReason?: string;
  organizationSeparationReason?: string;
  settlementSeparationReason?: string;
  uniquePositionCode?: string;
  originalUniquePositionCode?: string;
  consideredForFutureOpening?: boolean | null;
  blacklistReason?: string;
  blacklistComments?: string;
}

export interface UpdateEmployeeDto extends Omit<Partial<CreateEmployeeDto>, 'departmentId' | 'projectId'> {
  fullName: string;
  designation: string;
  departmentId?: string | null;
  projectId?: string | null;
  officeLocation: string;
  status: number;
  phoneNumber?: string | null;
}

export interface DeviceDto {
  id: string;
  assetId?: string;
  assetTag?: string;
  hostname: string;
  operatingSystem: string;
  osVersion: string;
  osBuild: string;
  architecture: string;
  cpuName: string;
  cpuCores: number;
  totalRamGb: number;
  diskCapacityGb: number;
  diskFreeSpaceGb: number;
  primaryIpAddress: string;
  macAddress: string;
  systemSerialNumber: string;
  agentVersion: string;
  status: number; // 0=NeverSeen, 1=Online, 2=Offline, 3=Pending, 4=Revoked
  lastHeartbeatUtc?: string;
  bootTimeUtc?: string;
  isRevoked: boolean;
  assignedEmployeeName?: string;
  assignedEmployeeEmail?: string | null;
  assignedEmployeeEmails?: string[];
  assignedEmployeeId?: string | null;
  department?: string | null;
  officeLocation?: string | null;
  installNotes?: string | null;
}

export interface DeviceDetailDto extends DeviceDto {
  logicalProcessors: number;
  totalRamBytes: number;
  biosVersion?: string;
  lastScanUtc?: string;
  latestLocation?: DeviceLocationDto;
  recentHeartbeats: DeviceHeartbeatDto[];
  drives: DeviceDriveDto[];
  memoryModules: DeviceMemoryModuleDto[];
}

export interface DeviceDriveDto {
  driveLetter: string;
  totalBytes: number;
  freeBytes: number;
  fileSystem: string;
}

export interface DeviceMemoryModuleDto {
  capacityBytes: number;
  speedMhz?: number;
  manufacturer?: string;
  partNumber?: string;
  deviceLocator?: string;
}

export interface DeviceHeartbeatDto {
  timestampUtc: string;
  cpuUsagePercent: number;
  ramUsagePercent: number;
  diskUsagePercent: number;
  activeIpAddress: string;
  uptimeSeconds: number;
  status: number;
}

export interface DeviceLocationDto {
  id: string;
  deviceId: string;
  timestampUtc: string;
  receivedAtUtc: string;
  latitude: number;
  longitude: number;
  accuracyMeters?: number;
  provider: number; // 1=WindowsLocationApi, 2=IpGeolocationFallback
  isApproximate: boolean;
  city?: string;
  country?: string;
}

export interface CreateEnrollmentInvitationRequest {
  assetId?: string;
  expirationHours?: number;
}

export interface EnrollmentInvitationDto {
  id: string;
  enrollmentToken: string;
  assetId?: string;
  assetTag?: string;
  expiresAtUtc: string;
  status: number;
  enrollmentCliCommand: string;
}

export interface DashboardStatsDto {
  totalAssets: number;
  assignedAssets: number;
  inStockAssets: number;
  maintenanceAssets: number;
  totalDevices: number;
  onlineDevices: number;
  offlineDevices: number;
  revokedDevices: number;
  totalEmployees: number;
  recentActivities: RecentActivityDto[];
}

export interface RecentActivityDto {
  id: string;
  action: string;
  description: string;
  userEmail: string;
  timestampUtc: string;
}

export interface AuditLogDto {
  id: string;
  userId?: string;
  userEmail: string;
  action: string;
  entityName: string;
  entityId?: string;
  oldValues?: string;
  newValues?: string;
  ipAddress?: string;
  timestampUtc: string;
}


export interface UpdateTenantRequest {
  name?: string;
  displayName: string;
  logoUrl?: string;
  primaryDomain?: string;
  timeZone: string;
  locale: string;
  status: number;
  features?: FeatureSettingsDto;
}

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

export interface AssignTenantAdminRequest {
  email: string;
  fullName: string;
  password: string;
  role?: number;
}

export interface AddTenantTeamMemberRequest {
  email: string;
  fullName: string;
  password: string;
  role: number;
}

export interface TenantUserDto {
  id: string;
  email: string;
  fullName: string;
  role: number;
  isActive: boolean;
  joinedAtUtc: string;
}

// --- Wallpapers & Screen Lock Module ---

export type WallpaperStyleValue = 1 | 2 | 3 | 4 | 5; // 1=Fill, 2=Fit, 3=Stretch, 4=Center, 5=Span
export type ConfigurationRuleTypeValue = 1 | 2; // 1=Wallpaper, 2=ScreenLock
export type ConfigurationTargetTypeValue = 1 | 2 | 3; // 1=AllTenantDevices, 2=Department, 3=IndividualDevice

export interface WallpaperTemplateDto {
  id: string;
  name: string;
  description?: string | null;
  desktopFileName: string;
  desktopContentType: string;
  desktopFileSizeBytes: number;
  desktopSha256Hash: string;
  desktopWidth: number;
  desktopHeight: number;
  wallpaperStyle: WallpaperStyleValue;
  lockScreenFileName?: string | null;
  lockScreenContentType?: string | null;
  lockScreenFileSizeBytes?: number | null;
  lockScreenSha256Hash?: string | null;
  lockScreenWidth?: number | null;
  lockScreenHeight?: number | null;
  useDesktopImageForLockScreen: boolean;
  isActive: boolean;
  isTenantDefault: boolean;
  activeRuleCount: number;
  createdAtUtc: string;
  updatedAtUtc?: string | null;
}

export interface ScreenLockTemplateDto {
  id: string;
  name: string;
  description?: string | null;
  inactivityTimeoutSecs: number;
  monitorTimeoutAcMinutes?: number | null;
  monitorTimeoutDcMinutes?: number | null;
  isActive: boolean;
  isTenantDefault: boolean;
  activeRuleCount: number;
  createdAtUtc: string;
  updatedAtUtc?: string | null;
}

export interface CreateScreenLockTemplateRequest {
  name: string;
  description?: string | null;
  inactivityTimeoutSecs: number;
  monitorTimeoutAcMinutes?: number | null;
  monitorTimeoutDcMinutes?: number | null;
  applyToAllDevices: boolean;
  scheduledAtUtc?: string | null;
}

export interface UpdateScreenLockTemplateRequest {
  name: string;
  description?: string | null;
  inactivityTimeoutSecs: number;
  monitorTimeoutAcMinutes?: number | null;
  monitorTimeoutDcMinutes?: number | null;
  isActive: boolean;
}

export interface DeviceConfigurationRuleDto {
  id: string;
  ruleType: ConfigurationRuleTypeValue;
  targetType: ConfigurationTargetTypeValue;
  targetDeviceId?: string | null;
  targetDeviceHostname?: string | null;
  targetDepartmentId?: string | null;
  targetDepartmentName?: string | null;
  wallpaperTemplateId?: string | null;
  wallpaperTemplateName?: string | null;
  screenLockTemplateId?: string | null;
  screenLockTemplateName?: string | null;
  isResetRule: boolean;
  scheduledAtUtc?: string | null;
  isActive: boolean;
  createdAtUtc: string;
  updatedAtUtc?: string | null;
}

export interface ApplyConfigurationRuleRequest {
  ruleType: ConfigurationRuleTypeValue;
  targetType: ConfigurationTargetTypeValue;
  targetDeviceId?: string | null;
  targetDepartmentId?: string | null;
  wallpaperTemplateId?: string | null;
  screenLockTemplateId?: string | null;
  scheduledAtUtc?: string | null;
  replaceOverrides?: boolean;
}

export interface ResetDevicePolicyRequest {
  resetDesktop: boolean;
  resetLockScreen: boolean;
  resetScreenLockTimeout: boolean;
}

export interface DevicePolicyStatusDto {
  deviceId: string;
  hostname: string;
  operatingSystem: string;
  departmentName?: string | null;
  effectiveWallpaperRuleId?: string | null;
  effectiveWallpaperTemplateId?: string | null;
  effectiveWallpaperTemplateName?: string | null;
  effectiveScreenLockRuleId?: string | null;
  effectiveScreenLockTemplateId?: string | null;
  effectiveScreenLockTemplateName?: string | null;
  configuredInactivityTimeoutSecs?: number | null;
  configuredMonitorTimeoutAcMinutes?: number | null;
  configuredMonitorTimeoutDcMinutes?: number | null;
  desktopStatus: number;
  lockScreenStatus: number;
  screenLockStatus: number;
  detectedOsEdition?: string | null;
  appliedInactivityTimeoutSecs?: number | null;
  appliedMonitorTimeoutAcMinutes?: number | null;
  appliedMonitorTimeoutDcMinutes?: number | null;
  desktopErrorMessage?: string | null;
  lockScreenErrorMessage?: string | null;
  screenLockErrorMessage?: string | null;
  policyConflictDetected: boolean;
  conflictDetails?: string | null;
  lastCheckedAtUtc?: string | null;
  lastAppliedAtUtc?: string | null;
  attemptCount: number;
  isOnline?: boolean;
  osBuild?: string | null;
  agentVersion?: string | null;
  lastHeartbeatUtc?: string | null;
  effectiveRuleTargetType?: ConfigurationTargetTypeValue | null;
  expectedVersionHash?: string | null;
  appliedVersionHash?: string | null;
  isOutOfSync?: boolean;
  isOverriddenByResetRule?: boolean;
  scheduledAtUtc?: string | null;
  desktopReason?: string | null;
  lockScreenReason?: string | null;
  screenLockReason?: string | null;
}

export interface PagedDevicePolicyStatusResult {
  data: DevicePolicyStatusDto[];
  total: number;
  page: number;
  pageSize: number;
}

export interface DepartmentLookupDto {
  id: string;
  name: string;
  code: string;
}

export interface WallpaperStatusBroadcastDto {
  tenantId: string;
  deviceId: string;
  hostname: string;
  desktopStatus: number;
  lockScreenStatus: number;
  screenLockStatus: number;
  detectedOsEdition?: string | null;
  policyConflictDetected: boolean;
  conflictDetails?: string | null;
  lastCheckedAtUtc?: string | null;
  lastAppliedAtUtc?: string | null;
}

export interface OrgEnrollmentKeyStatusDto {
  hasKey: boolean;
  enabled: boolean;
  keyPrefix?: string | null;
  expiresAtUtc?: string | null;
  autoApprove: boolean;
  maxDevices?: number | null;
  enrolledCount: number;
}

export interface UpdateOrgEnrollmentKeySettingsRequest {
  enabled: boolean;
  autoApprove: boolean;
  expiresAtUtc?: string | null;
  maxDevices?: number | null;
}

// --- Inactivity Lock & Offline Unlock Key Module ---

export interface InactivityLockPolicyDto {
  id?: string | null;
  deviceId?: string | null;
  isEnabled: boolean;
  policyMode: 1 | 2; // 1=Duration, 2=CutoffDateTime
  maxOfflineMinutes?: number | null;
  cutoffAtUtc?: string | null;
  updatedByEmail?: string | null;
  updatedAtUtc?: string | null;
}

export interface UpdateInactivityLockPolicyRequest {
  isEnabled: boolean;
  policyMode: 1 | 2;
  maxOfflineMinutes?: number | null;
  cutoffAtUtc?: string | null;
}

export interface InactivityLockDeviceDto {
  deviceId: string;
  hostname: string;
  assignedEmployeeName?: string | null;
  department?: string | null;
  lastHeartbeatUtc?: string | null;
  elapsedOfflineMinutes?: number | null;
  hasDeviceOverride: boolean;
  isEnabled: boolean;
  policyMode: 1 | 2;
  effectiveMaxOfflineMinutes?: number | null;
  effectiveCutoffAtUtc?: string | null;
  status: number; // 0=Disabled, 1=Active, 2=Warning, 3=LockDue, 4=Locked
  lastLockEventAtUtc?: string | null;
  lastUnlockAtUtc?: string | null;
}

export interface GeneratedUnlockKeyDto {
  deviceId: string;
  hostname: string;
  unlockKey: string;
  counterUsed: number;
  generatedAtUtc: string;
  expiresAtUtc: string;
}

export interface DeviceUnlockKeyLogDto {
  id: string;
  deviceId: string;
  hostname: string;
  generatedByEmail: string;
  generatedAtUtc: string;
  expiresAtUtc?: string | null;
  counterUsed: number;
  unlockedAtUtc?: string | null;
  unlockNotes?: string | null;
}
