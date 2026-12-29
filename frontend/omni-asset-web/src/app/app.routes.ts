import { Routes } from '@angular/router';
import { authGuard, platformGuard, tenantManagerGuard, wallpapersGuard } from './guards/auth.guard';
import { LoginComponent } from './pages/login/login.component';
import { DashboardComponent } from './pages/dashboard/dashboard.component';
import { AssetsComponent } from './pages/assets/assets.component';
import { AssetDetailComponent } from './pages/assets/asset-detail.component';
import { AssetAssignmentResponseComponent } from './pages/assets/asset-assignment-response.component';
import { AssetReturnReportComponent } from './pages/assets/asset-return-report.component';
import { EmployeesComponent } from './pages/employees/employees.component';
import { EmployeeDetailComponent } from './pages/employees/employee-detail.component';
import { DevicesComponent } from './pages/devices/devices.component';
import { EnrollmentComponent } from './pages/enrollment/enrollment.component';
import { LocationMapComponent } from './pages/location-map/location-map.component';
import { AuditLogsComponent } from './pages/audit-logs/audit-logs.component';
import { SettingsComponent } from './pages/settings/settings.component';
import { PlatformAdminComponent } from './pages/platform-admin/platform-admin.component';
import { TenantOperationsComponent } from './pages/tenant-operations/tenant-operations.component';
import { WallpapersComponent } from './pages/wallpapers/wallpapers.component';
import { InactivityLockComponent } from './pages/inactivity-lock/inactivity-lock.component';

export const routes: Routes = [
  { path: 'login', component: LoginComponent },
  { path: 'asset-assignment', component: AssetAssignmentResponseComponent },
  { path: 'asset-return', component: AssetReturnReportComponent },
  { path: 'dashboard', component: DashboardComponent, canActivate: [authGuard] },
  { path: 'assets', component: AssetsComponent, canActivate: [authGuard] },
  { path: 'assets/:id', component: AssetDetailComponent, canActivate: [authGuard] },
  { path: 'employees', component: EmployeesComponent, canActivate: [authGuard] },
  { path: 'employees/:id', component: EmployeeDetailComponent, canActivate: [authGuard] },
  { path: 'devices', component: DevicesComponent, canActivate: [authGuard] },
  { path: 'wallpapers', component: WallpapersComponent, canActivate: [wallpapersGuard] },
  { path: 'inactivity-lock', component: InactivityLockComponent, canActivate: [wallpapersGuard] },
  { path: 'enrollment', component: EnrollmentComponent, canActivate: [authGuard] },
  { path: 'location-map', component: LocationMapComponent, canActivate: [authGuard] },
  { path: 'audit-logs', component: AuditLogsComponent, canActivate: [authGuard] },
  { path: 'settings', component: SettingsComponent, canActivate: [authGuard] },
  { path: 'team', component: TenantOperationsComponent, canActivate: [tenantManagerGuard] },
  { path: 'platform', component: PlatformAdminComponent, canActivate: [platformGuard] },
  { path: '', redirectTo: 'dashboard', pathMatch: 'full' },
  { path: '**', redirectTo: 'dashboard' }
];
