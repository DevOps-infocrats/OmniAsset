import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, Subject } from 'rxjs';
import * as signalR from '@microsoft/signalr';
import {
  AssetDto,
  CreateAssetDto,
  UpdateAssetDto,
  AssetAssignmentHistoryDto,
  EmployeeDto,
  CreateEmployeeDto,
  UpdateEmployeeDto,
  EmployeeCsvImportResult,
  ChangeApprovalRequestDto,
  ChangeRequestReceiptDto,
  DeletedRecordDto,
  ReviewChangeRequestDto,
  DeviceDto,
  DeviceDetailDto,
  EnrollmentInvitationDto,
  CreateEnrollmentInvitationRequest,
  DeviceLocationDto,
  DashboardStatsDto,
  AuditLogDto,
  TenantSummaryDto,
  TenantDetailDto,
  CreateTenantRequest,
  UpdateTenantRequest,
  TenantSettingsDto,
  FeatureSettingsDto,
  PagedResult,
  AssignTenantAdminRequest,
  TenantUserDto,
  AddTenantTeamMemberRequest
} from '../models/models';

const API_BASE = 'http://localhost:5117/api/v1';

export interface AssetImportPreviewRow {
  rowNumber: number;
  assetId: string;
  assetType: string;
  manufacturer: string;
  model: string;
  serialNumber: string;
  condition: string;
  status: string;
  purchaseDate: string;
  warrantyExpiry: string;
  remarks: string;
  isValid: boolean;
  errors: string[];
}

export interface AssetImportPreview {
  totalRows: number;
  validRows: number;
  invalidRows: number;
  rows: AssetImportPreviewRow[];
}

export interface AssetImportResult {
  importedCount: number;
}

@Injectable({ providedIn: 'root' })
export class TenantService {
  constructor(private http: HttpClient) {}

  getTenants(
    search?: string,
    status?: number,
    page = 1,
    pageSize = 50,
    sortBy?: string,
    sortDescending = false
  ): Observable<PagedResult<TenantDetailDto>> {
    let params: any = { page, pageSize, sortDescending };
    if (search) params.search = search;
    if (status !== undefined && status !== null) params.status = status;
    if (sortBy) params.sortBy = sortBy;
    return this.http.get<PagedResult<TenantDetailDto>>(`${API_BASE}/platform/tenants`, { params });
  }

  getAllTenants(): Observable<TenantSummaryDto[]> {
    return this.http.get<TenantSummaryDto[]>(`${API_BASE}/platform/tenants/all-summaries`);
  }

  getTenantById(id: string): Observable<TenantDetailDto> {
    return this.http.get<TenantDetailDto>(`${API_BASE}/platform/tenants/${id}`);
  }

  createTenant(req: CreateTenantRequest): Observable<TenantDetailDto> {
    return this.http.post<TenantDetailDto>(`${API_BASE}/platform/tenants`, req);
  }

  updateTenant(id: string, req: UpdateTenantRequest): Observable<TenantDetailDto> {
    return this.http.put<TenantDetailDto>(`${API_BASE}/platform/tenants/${id}`, req);
  }

  setTenantStatus(id: string, status: number): Observable<void> {
    return this.http.put<void>(`${API_BASE}/platform/tenants/${id}/status`, status);
  }

  assignTenantAdmin(id: string, req: AssignTenantAdminRequest): Observable<TenantUserDto> {
    return this.http.post<TenantUserDto>(`${API_BASE}/platform/tenants/${id}/admins`, req);
  }

  getTenantUsers(id: string): Observable<TenantUserDto[]> {
    return this.http.get<TenantUserDto[]>(`${API_BASE}/platform/tenants/${id}/users`);
  }

  updateTenantFeatures(id: string, features: FeatureSettingsDto): Observable<FeatureSettingsDto> {
    return this.http.put<FeatureSettingsDto>(`${API_BASE}/platform/tenants/${id}/features`, features);
  }

  seedDevelopmentCompanies(): Observable<TenantDetailDto[]> {
    return this.http.post<TenantDetailDto[]>(`${API_BASE}/platform/tenants/seed-development-companies`, {});
  }

  getTenantSettings(): Observable<TenantSettingsDto> {
    return this.http.get<TenantSettingsDto>(`${API_BASE}/tenant/settings`);
  }

  updateTenantSettings(settings: TenantSettingsDto): Observable<TenantSettingsDto> {
    return this.http.put<TenantSettingsDto>(`${API_BASE}/tenant/settings`, settings);
  }
}

@Injectable({ providedIn: 'root' })
export class TenantWorkspaceService {
  constructor(private http: HttpClient) {}

  getTeam(): Observable<TenantUserDto[]> {
    return this.http.get<TenantUserDto[]>(`${API_BASE}/tenant/team`);
  }

  addTeamMember(request: AddTenantTeamMemberRequest): Observable<TenantUserDto> {
    return this.http.post<TenantUserDto>(`${API_BASE}/tenant/team`, request);
  }

  getPendingChangeRequests(): Observable<ChangeApprovalRequestDto[]> {
    return this.http.get<ChangeApprovalRequestDto[]>(`${API_BASE}/tenant/change-requests`);
  }

  reviewChangeRequest(id: string, decision: ReviewChangeRequestDto): Observable<ChangeApprovalRequestDto> {
    return this.http.post<ChangeApprovalRequestDto>(`${API_BASE}/tenant/change-requests/${id}/review`, decision);
  }
}

@Injectable({ providedIn: 'root' })
export class AssetService {
  constructor(private http: HttpClient) {}

  getAssets(search?: string, status?: number, page = 1, pageSize = 50): Observable<{ data: AssetDto[]; total: number }> {
    let params: any = { page, pageSize };
    if (search) params.search = search;
    if (status !== undefined && status !== null) params.status = status;
    return this.http.get<{ data: AssetDto[]; total: number }>(`${API_BASE}/assets`, { params });
  }

  getAssetById(id: string): Observable<AssetDto> {
    return this.http.get<AssetDto>(`${API_BASE}/assets/${id}`);
  }

  createAsset(dto: CreateAssetDto): Observable<AssetDto> {
    return this.http.post<AssetDto>(`${API_BASE}/assets`, dto);
  }

  updateAsset(id: string, dto: UpdateAssetDto): Observable<ChangeRequestReceiptDto> {
    return this.http.put<ChangeRequestReceiptDto>(`${API_BASE}/assets/${id}`, dto);
  }

  assignAsset(id: string, employeeId: string, remarks?: string): Observable<AssetDto> {
    return this.http.post<AssetDto>(`${API_BASE}/assets/${id}/assign`, { employeeId, remarks });
  }

  returnAsset(id: string, remarks?: string): Observable<AssetDto> {
    return this.http.post<AssetDto>(`${API_BASE}/assets/${id}/return`, { remarks });
  }

  getAssetHistory(id: string): Observable<AssetAssignmentHistoryDto[]> {
    return this.http.get<AssetAssignmentHistoryDto[]>(`${API_BASE}/assets/${id}/history`);
  }

  confirmAssetAssignment(token: string, accepted: boolean): Observable<{ message: string }> {
    return this.http.post<{ message: string }>(`${API_BASE}/assets/workflow/assignment-confirmation`, { token, accepted });
  }

  submitAssetReturnReport(token: string, condition: number, remarks?: string): Observable<{ message: string }> {
    return this.http.post<{ message: string }>(`${API_BASE}/assets/workflow/return-report`, { token, condition, remarks });
  }

  requestAssetReturnReport(id: string): Observable<{ message: string }> {
    return this.http.post<{ message: string }>(`${API_BASE}/assets/${id}/return-report-request`, {});
  }

  deleteAsset(id: string): Observable<ChangeRequestReceiptDto> {
    return this.http.delete<ChangeRequestReceiptDto>(`${API_BASE}/assets/${id}`);
  }
    downloadImportTemplate(): Observable<Blob> {
    return this.http.get(
      `${API_BASE}/assets/import/template`,
      { responseType: 'blob' }
    );
  }

  previewAssetImport(file: File): Observable<AssetImportPreview> {
    const formData = new FormData();
    formData.append('file', file);

    return this.http.post<AssetImportPreview>(
      `${API_BASE}/assets/import/preview`,
      formData
    );
  }

  confirmAssetImport(file: File): Observable<AssetImportResult> {
    const formData = new FormData();
    formData.append('file', file);

    return this.http.post<AssetImportResult>(
      `${API_BASE}/assets/import/confirm`,
      formData
    );
  }

  exportAssets(search?: string, status?: number): Observable<Blob> {
    const params: any = {};

    if (search) params.search = search;
    if (status !== undefined && status !== null) {
      params.status = status;
    }

    return this.http.get(`${API_BASE}/assets/export`, {
      params,
      responseType: 'blob'
    });
  }
}

@Injectable({ providedIn: 'root' })
export class EmployeeService {
  constructor(private http: HttpClient) {}

  getEmployees(search?: string, page = 1, pageSize = 50): Observable<{ data: EmployeeDto[]; total: number }> {
    let params: any = { page, pageSize };
    if (search) params.search = search;
    return this.http.get<{ data: EmployeeDto[]; total: number }>(`${API_BASE}/employees`, { params });
  }

  createEmployee(dto: CreateEmployeeDto): Observable<EmployeeDto> {
    return this.http.post<EmployeeDto>(`${API_BASE}/employees`, dto);
  }

  updateEmployee(id: string, dto: UpdateEmployeeDto): Observable<ChangeRequestReceiptDto> {
    return this.http.put<ChangeRequestReceiptDto>(`${API_BASE}/employees/${id}`, dto);
  }

  getEmployeeById(id: string): Observable<EmployeeDto> {
    return this.http.get<EmployeeDto>(`${API_BASE}/employees/${id}`);
  }

  deleteEmployee(id: string): Observable<ChangeRequestReceiptDto> {
    return this.http.delete<ChangeRequestReceiptDto>(`${API_BASE}/employees/${id}`);
  }

  importCsv(file: File): Observable<EmployeeCsvImportResult> {
    const formData = new FormData();
    formData.append('file', file);
    return this.http.post<EmployeeCsvImportResult>(`${API_BASE}/employees/import-csv`, formData);
  }

  exportCsv(): Observable<Blob> {
    return this.http.get(`${API_BASE}/employees/export-csv`, { responseType: 'blob' });
  }

  downloadCsvTemplate(): Observable<Blob> {
    return this.http.get(`${API_BASE}/employees/csv-template`, { responseType: 'blob' });
  }
}

@Injectable({ providedIn: 'root' })
export class ChangeApprovalService {
  constructor(private http: HttpClient) {}

  getPendingRequests(): Observable<ChangeApprovalRequestDto[]> {
    return this.http.get<ChangeApprovalRequestDto[]>(`${API_BASE}/platform/change-requests`);
  }

  reviewRequest(id: string, decision: ReviewChangeRequestDto): Observable<ChangeApprovalRequestDto> {
    return this.http.post<ChangeApprovalRequestDto>(`${API_BASE}/platform/change-requests/${id}/review`, decision);
  }

  getDeletedRecords(): Observable<DeletedRecordDto[]> {
    return this.http.get<DeletedRecordDto[]>(`${API_BASE}/platform/change-requests/deleted`);
  }

  restoreDeletedRecord(entityType: string, id: string): Observable<void> {
    return this.http.post<void>(`${API_BASE}/platform/change-requests/deleted/${entityType}/${id}/restore`, {});
  }
}

@Injectable({ providedIn: 'root' })
export class DeviceService {
  constructor(private http: HttpClient) {}

  getDevices(search?: string, status?: number, page = 1, pageSize = 50): Observable<{ data: DeviceDto[]; total: number }> {
    let params: any = { page, pageSize };
    if (search) params.search = search;
    if (status !== undefined && status !== null) params.status = status;
    return this.http.get<{ data: DeviceDto[]; total: number }>(`${API_BASE}/devices`, { params });
  }

  getDeviceById(id: string): Observable<DeviceDetailDto> {
    return this.http.get<DeviceDetailDto>(`${API_BASE}/devices/${id}`);
  }

  revokeDevice(id: string, reason?: string): Observable<void> {
    return this.http.post<void>(`${API_BASE}/devices/${id}/revoke`, { reason });
  }

  reactivateDevice(id: string): Observable<void> {
    return this.http.post<void>(`${API_BASE}/devices/${id}/reactivate`, {});
  }

  getInvitations(): Observable<EnrollmentInvitationDto[]> {
    return this.http.get<EnrollmentInvitationDto[]>(`${API_BASE}/device-enrollment/invitations`);
  }

  createInvitation(req: CreateEnrollmentInvitationRequest): Observable<EnrollmentInvitationDto> {
    return this.http.post<EnrollmentInvitationDto>(`${API_BASE}/device-enrollment/invitation`, req);
  }
}

@Injectable({ providedIn: 'root' })
export class LocationService {
  constructor(private http: HttpClient) {}

  getLatestLocations(): Observable<DeviceLocationDto[]> {
    return this.http.get<DeviceLocationDto[]>(`${API_BASE}/locations/latest`);
  }

  getDeviceLocationHistory(deviceId: string, limit = 50): Observable<DeviceLocationDto[]> {
    return this.http.get<DeviceLocationDto[]>(`${API_BASE}/locations/devices/${deviceId}?limit=${limit}`);
  }
}

@Injectable({ providedIn: 'root' })
export class DashboardService {
  constructor(private http: HttpClient) {}

  getTenantDashboardStats(): Observable<DashboardStatsDto> {
    return this.http.get<DashboardStatsDto>(`${API_BASE}/dashboard/stats`);
  }

  getPlatformDashboardStats(): Observable<any> {
    return this.http.get<any>(`${API_BASE}/platform/dashboard`);
  }

  getAuditLogs(page = 1, pageSize = 50): Observable<AuditLogDto[]> {
    return this.http.get<AuditLogDto[]>(`${API_BASE}/dashboard/audit-logs?page=${page}&pageSize=${pageSize}`);
  }
}

@Injectable({ providedIn: 'root' })
export class SignalRService {
  private hubConnection?: signalR.HubConnection;
  deviceUpdates$ = new Subject<any>();
  assetUpdates$ = new Subject<void>();

  startConnection(token: string): void {
    if (this.hubConnection && this.hubConnection.state !== signalR.HubConnectionState.Disconnected) {
      return;
    }

    this.hubConnection = new signalR.HubConnectionBuilder()
      .withUrl('http://localhost:5117/hubs/devices', {
        accessTokenFactory: () => token
      })
      .withAutomaticReconnect()
      .build();

    this.hubConnection.on('DeviceEnrolled', data => this.deviceUpdates$.next({ event: 'enrolled', data }));
    this.hubConnection.on('DeviceHeartbeatReceived', data => this.deviceUpdates$.next({ event: 'heartbeat', data }));
    this.hubConnection.on('DeviceStatusChanged', data => this.deviceUpdates$.next({ event: 'status', data }));
    this.hubConnection.on('AssetAssignmentConfirmed', () => {
      this.assetUpdates$.next();
      this.deviceUpdates$.next({ event: 'asset-assignment' });
    });

    this.hubConnection.start().catch(err => console.warn('SignalR connection error (falling back to REST polling):', err));
  }

  stopConnection(): void {
    this.hubConnection?.stop();
  }
}
