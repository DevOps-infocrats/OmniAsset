using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.Services;

public interface IEmployeeService
{
    Task<List<EmployeeDto>> GetEmployeesAsync(string? search, Guid? departmentId, Guid? projectId, EmploymentStatus? status, int page, int pageSize);
    Task<int> GetEmployeeCountAsync(string? search, Guid? departmentId, Guid? projectId, EmploymentStatus? status);
    Task<EmployeeDto> GetEmployeeByIdAsync(Guid id);
    Task<EmployeeDto> CreateEmployeeAsync(CreateEmployeeDto dto);
    Task<EmployeeDto> UpdateEmployeeAsync(Guid id, UpdateEmployeeDto dto);
    Task DeleteEmployeeAsync(Guid id);
    Task<CsvImportResult> ImportEmployeesCsvAsync(Stream csvStream);
    Task<byte[]> ExportEmployeesCsvAsync();
    byte[] GetEmployeeCsvTemplate();
}

public class EmployeeService : IEmployeeService
{
    private static readonly string[] EmployeeCsvHeaders =
    [
        "Prefix", "First name", "Middle name", "Last name", "Employee Code", "Biometric Id",
        "Date of birth", "Gender", "Blood group", "Nationality", "Work email", "Mobile number",
        "Date of joining", "Employment type", "Employment status", "Company", "Business Unit",
        "Department", "Sub department", "Designation", "Region", "Branch", "Sub branch", "Job Role",
        "Level", "Skill Type", "Reporting manager", "Functional manager", "Date of Leaving",
        "Date of Resignation", "Date of settlement", "Date of Confirmation", "Employee Other Status Id",
        "Other Status Date", "Other Status Remarks", "ISDcode", "Employee separation reason",
        "Organization separation reason", "Settlement separation reason", "Unique position code",
        "Original unique position code", "Considered for future opening", "Blacklist reason", "Blacklist comments",
        "Project", "Office Location"
    ];

    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IAuditService _auditService;

    public EmployeeService(IAppDbContext db, ITenantContext tenantContext, IAuditService auditService)
    {
        _db = db;
        _tenantContext = tenantContext;
        _auditService = auditService;
    }

    private Guid RequireTenantId() =>
        _tenantContext.CurrentTenantId ?? throw new TenantIsolationException("Tenant context is required.");

    public async Task<List<EmployeeDto>> GetEmployeesAsync(string? search, Guid? departmentId, Guid? projectId, EmploymentStatus? status, int page, int pageSize)
    {
        var tenantId = RequireTenantId();
        var query = _db.Employees
            .Include(e => e.Department)
            .Include(e => e.Project)
            .Include(e => e.AssignedAssets)
            .Where(e => e.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(e => e.FullName.ToLower().Contains(s)
                                  || e.EmployeeCode.ToLower().Contains(s)
                                  || e.OfficialEmail.ToLower().Contains(s));
        }

        if (departmentId.HasValue) query = query.Where(e => e.DepartmentId == departmentId.Value);
        if (projectId.HasValue) query = query.Where(e => e.ProjectId == projectId.Value);
        if (status.HasValue) query = query.Where(e => e.Status == status.Value);

        var list = await query
            .OrderBy(e => e.FullName)
            .Skip((Math.Max(1, page) - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return list.Select(MapDto).ToList();
    }

    public async Task<int> GetEmployeeCountAsync(string? search, Guid? departmentId, Guid? projectId, EmploymentStatus? status)
    {
        var tenantId = RequireTenantId();
        var query = _db.Employees.Where(e => e.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(e => e.FullName.ToLower().Contains(s)
                                  || e.EmployeeCode.ToLower().Contains(s)
                                  || e.OfficialEmail.ToLower().Contains(s));
        }

        if (departmentId.HasValue) query = query.Where(e => e.DepartmentId == departmentId.Value);
        if (projectId.HasValue) query = query.Where(e => e.ProjectId == projectId.Value);
        if (status.HasValue) query = query.Where(e => e.Status == status.Value);

        return await query.CountAsync();
    }

    public async Task<EmployeeDto> GetEmployeeByIdAsync(Guid id)
    {
        var tenantId = RequireTenantId();
        var employee = await _db.Employees
            .Include(e => e.Department)
            .Include(e => e.Project)
            .Include(e => e.AssignedAssets)
            .FirstOrDefaultAsync(e => e.Id == id && e.TenantId == tenantId);

        if (employee == null)
            throw new NotFoundException(nameof(Employee), id);

        return MapDto(employee);
    }

    public async Task<EmployeeDto> CreateEmployeeAsync(CreateEmployeeDto dto)
    {
        var tenantId = RequireTenantId();
        var code = dto.EmployeeCode.Trim();
        var email = dto.OfficialEmail.Trim().ToLowerInvariant();
        var fullNameFromParts = string.Join(' ', new[]
        {
            dto.Prefix,
            dto.FirstName,
            dto.MiddleName,
            dto.LastName
        }.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value!.Trim()));
        var fullName = !string.IsNullOrWhiteSpace(dto.FirstName) || !string.IsNullOrWhiteSpace(dto.LastName)
            ? fullNameFromParts
            : dto.FullName.Trim();
        var departmentName = TrimOrNull(dto.DepartmentName);
        var departmentId = dto.DepartmentId;

        if (!departmentId.HasValue && departmentName is not null)
        {
            var matchingDepartment = await _db.Departments.FirstOrDefaultAsync(department =>
                department.TenantId == tenantId &&
                department.Name.ToLower() == departmentName.ToLower());
            departmentId = matchingDepartment?.Id;
        }

        var codeExists = await _db.Employees.AnyAsync(e => e.TenantId == tenantId && e.EmployeeCode == code);
        if (codeExists)
            throw new ConflictException($"Employee code '{code}' already exists in this tenant.");

        var emailExists = await _db.Employees.AnyAsync(e => e.TenantId == tenantId && e.OfficialEmail == email);
        if (emailExists)
            throw new ConflictException($"Official email '{email}' is already in use by another employee.");

        // Prevent cross-tenant foreign key assignment for Department and Project
        if (departmentId.HasValue)
        {
            var dept = await _db.Departments.FirstOrDefaultAsync(d => d.Id == departmentId.Value && d.TenantId == tenantId);
            if (dept == null)
                throw new TenantIsolationException("Department does not belong to the current tenant.");
        }

        if (dto.ProjectId.HasValue)
        {
            var proj = await _db.Projects.FirstOrDefaultAsync(p => p.Id == dto.ProjectId.Value && p.TenantId == tenantId);
            if (proj == null)
                throw new TenantIsolationException("Project does not belong to the current tenant.");
        }

        var employee = new Employee
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            EmployeeCode = code,
            FullName = fullName,
            OfficialEmail = email,
            Designation = dto.Designation.Trim(),
            DepartmentId = departmentId,
            ProjectId = dto.ProjectId,
            OfficeLocation = dto.OfficeLocation.Trim(),
            PhoneNumber = dto.PhoneNumber?.Trim(),
            Status = GetSystemEmploymentStatus(dto.EmploymentStatusText),
            Prefix = TrimOrNull(dto.Prefix),
            FirstName = TrimOrNull(dto.FirstName),
            MiddleName = TrimOrNull(dto.MiddleName),
            LastName = TrimOrNull(dto.LastName),
            BiometricId = TrimOrNull(dto.BiometricId),
            DateOfBirth = dto.DateOfBirth?.Date,
            Gender = TrimOrNull(dto.Gender),
            BloodGroup = TrimOrNull(dto.BloodGroup),
            Nationality = TrimOrNull(dto.Nationality),
            DateOfJoining = dto.DateOfJoining?.Date,
            EmploymentType = TrimOrNull(dto.EmploymentType),
            EmploymentStatusText = TrimOrNull(dto.EmploymentStatusText) ?? EmploymentStatus.Active.ToString(),
            Company = TrimOrNull(dto.Company),
            BusinessUnit = TrimOrNull(dto.BusinessUnit),
            DepartmentName = departmentName,
            SubDepartment = TrimOrNull(dto.SubDepartment),
            Region = TrimOrNull(dto.Region),
            Branch = TrimOrNull(dto.Branch),
            SubBranch = TrimOrNull(dto.SubBranch),
            JobRole = TrimOrNull(dto.JobRole),
            Level = TrimOrNull(dto.Level),
            SkillType = TrimOrNull(dto.SkillType),
            ReportingManagerName = TrimOrNull(dto.ReportingManagerName),
            FunctionalManagerName = TrimOrNull(dto.FunctionalManagerName),
            DateOfLeaving = dto.DateOfLeaving?.Date,
            DateOfResignation = dto.DateOfResignation?.Date,
            DateOfSettlement = dto.DateOfSettlement?.Date,
            DateOfConfirmation = dto.DateOfConfirmation?.Date,
            EmployeeOtherStatusId = TrimOrNull(dto.EmployeeOtherStatusId),
            OtherStatusDate = dto.OtherStatusDate?.Date,
            OtherStatusRemarks = TrimOrNull(dto.OtherStatusRemarks),
            ISDCode = TrimOrNull(dto.ISDCode),
            EmployeeSeparationReason = TrimOrNull(dto.EmployeeSeparationReason),
            OrganizationSeparationReason = TrimOrNull(dto.OrganizationSeparationReason),
            SettlementSeparationReason = TrimOrNull(dto.SettlementSeparationReason),
            UniquePositionCode = TrimOrNull(dto.UniquePositionCode),
            OriginalUniquePositionCode = TrimOrNull(dto.OriginalUniquePositionCode),
            ConsideredForFutureOpening = dto.ConsideredForFutureOpening,
            BlacklistReason = TrimOrNull(dto.BlacklistReason),
            BlacklistComments = TrimOrNull(dto.BlacklistComments),
            CreatedAtUtc = DateTime.UtcNow
        };

        _db.Employees.Add(employee);
        await _db.SaveChangesAsync();

        await _auditService.LogTenantActivityAsync("CreateEmployee", nameof(Employee), employee.Id.ToString(), null, new { employee.EmployeeCode, employee.FullName });

        return await GetEmployeeByIdAsync(employee.Id);
    }

    public async Task<EmployeeDto> UpdateEmployeeAsync(Guid id, UpdateEmployeeDto dto)
    {
        var tenantId = RequireTenantId();
        if (string.IsNullOrWhiteSpace(dto.FullName))
            throw new ValidationException("Employee name is required.");

        var emp = await _db.Employees.FirstOrDefaultAsync(e => e.Id == id && e.TenantId == tenantId);
        if (emp == null)
            throw new NotFoundException(nameof(Employee), id);

        if (!string.IsNullOrWhiteSpace(dto.EmployeeCode)
            && !string.Equals(dto.EmployeeCode.Trim(), emp.EmployeeCode, StringComparison.OrdinalIgnoreCase)
            && await _db.Employees.AnyAsync(e => e.Id != id && e.TenantId == tenantId && e.EmployeeCode == dto.EmployeeCode.Trim()))
        {
            throw new ConflictException($"Employee code '{dto.EmployeeCode.Trim()}' is already in use.");
        }

        var officialEmail = TrimOrNull(dto.OfficialEmail)?.ToLowerInvariant();
        if (officialEmail is not null
            && !string.Equals(officialEmail, emp.OfficialEmail, StringComparison.OrdinalIgnoreCase)
            && await _db.Employees.AnyAsync(e => e.Id != id && e.TenantId == tenantId && e.OfficialEmail == officialEmail))
        {
            throw new ConflictException($"Employee email '{officialEmail}' is already in use.");
        }

        if (dto.DepartmentName is not null)
        {
            var departmentName = TrimOrNull(dto.DepartmentName);
            var department = departmentName is null
                ? null
                : await _db.Departments.FirstOrDefaultAsync(d =>
                    d.TenantId == tenantId && d.Name.ToLower() == departmentName.ToLower());
            emp.DepartmentId = department?.Id;
            emp.DepartmentName = departmentName;
        }
        else if (dto.DepartmentId.HasValue)
        {
            var department = await _db.Departments.FirstOrDefaultAsync(d =>
                d.Id == dto.DepartmentId.Value && d.TenantId == tenantId);
            if (department == null)
                throw new TenantIsolationException("Department does not belong to current tenant.");
            emp.DepartmentId = department.Id;
        }

        if (dto.ProjectId.HasValue)
        {
            var proj = await _db.Projects.FirstOrDefaultAsync(p => p.Id == dto.ProjectId.Value && p.TenantId == tenantId);
            if (proj == null)
                throw new TenantIsolationException("Project does not belong to current tenant.");
        }

        emp.EmployeeCode = string.IsNullOrWhiteSpace(dto.EmployeeCode) ? emp.EmployeeCode : dto.EmployeeCode.Trim();
        emp.OfficialEmail = officialEmail ?? emp.OfficialEmail;
        emp.Designation = dto.Designation.Trim();
        emp.ProjectId = dto.ProjectId;
        emp.OfficeLocation = dto.OfficeLocation.Trim();
        emp.Status = dto.Status;
        emp.EmploymentStatusText = dto.EmploymentStatusText is null
            ? dto.Status.ToString()
            : dto.EmploymentStatusText.Trim();
        emp.PhoneNumber = dto.PhoneNumber is null ? emp.PhoneNumber : TrimOrNull(dto.PhoneNumber);

        void SetOptionalText(string? value, Action<string?> assign)
        {
            if (value is not null)
                assign(TrimOrNull(value));
        }

        SetOptionalText(dto.Prefix, value => emp.Prefix = value);
        SetOptionalText(dto.FirstName, value => emp.FirstName = value);
        SetOptionalText(dto.MiddleName, value => emp.MiddleName = value);
        SetOptionalText(dto.LastName, value => emp.LastName = value);
        SetOptionalText(dto.BiometricId, value => emp.BiometricId = value);
        SetOptionalText(dto.Gender, value => emp.Gender = value);
        SetOptionalText(dto.BloodGroup, value => emp.BloodGroup = value);
        SetOptionalText(dto.Nationality, value => emp.Nationality = value);
        SetOptionalText(dto.EmploymentType, value => emp.EmploymentType = value);
        SetOptionalText(dto.Company, value => emp.Company = value);
        SetOptionalText(dto.BusinessUnit, value => emp.BusinessUnit = value);
        SetOptionalText(dto.SubDepartment, value => emp.SubDepartment = value);
        SetOptionalText(dto.Region, value => emp.Region = value);
        SetOptionalText(dto.Branch, value => emp.Branch = value);
        SetOptionalText(dto.SubBranch, value => emp.SubBranch = value);
        SetOptionalText(dto.JobRole, value => emp.JobRole = value);
        SetOptionalText(dto.Level, value => emp.Level = value);
        SetOptionalText(dto.SkillType, value => emp.SkillType = value);
        SetOptionalText(dto.ReportingManagerName, value => emp.ReportingManagerName = value);
        SetOptionalText(dto.FunctionalManagerName, value => emp.FunctionalManagerName = value);
        SetOptionalText(dto.EmployeeOtherStatusId, value => emp.EmployeeOtherStatusId = value);
        SetOptionalText(dto.OtherStatusRemarks, value => emp.OtherStatusRemarks = value);
        SetOptionalText(dto.ISDCode, value => emp.ISDCode = value);
        SetOptionalText(dto.EmployeeSeparationReason, value => emp.EmployeeSeparationReason = value);
        SetOptionalText(dto.OrganizationSeparationReason, value => emp.OrganizationSeparationReason = value);
        SetOptionalText(dto.SettlementSeparationReason, value => emp.SettlementSeparationReason = value);
        SetOptionalText(dto.UniquePositionCode, value => emp.UniquePositionCode = value);
        SetOptionalText(dto.OriginalUniquePositionCode, value => emp.OriginalUniquePositionCode = value);
        SetOptionalText(dto.BlacklistReason, value => emp.BlacklistReason = value);
        SetOptionalText(dto.BlacklistComments, value => emp.BlacklistComments = value);

        emp.DateOfBirth = dto.DateOfBirth?.Date ?? emp.DateOfBirth;
        emp.DateOfJoining = dto.DateOfJoining?.Date ?? emp.DateOfJoining;
        emp.DateOfLeaving = dto.DateOfLeaving?.Date ?? emp.DateOfLeaving;
        emp.DateOfResignation = dto.DateOfResignation?.Date ?? emp.DateOfResignation;
        emp.DateOfSettlement = dto.DateOfSettlement?.Date ?? emp.DateOfSettlement;
        emp.DateOfConfirmation = dto.DateOfConfirmation?.Date ?? emp.DateOfConfirmation;
        emp.OtherStatusDate = dto.OtherStatusDate?.Date ?? emp.OtherStatusDate;
        emp.ConsideredForFutureOpening = dto.ConsideredForFutureOpening ?? emp.ConsideredForFutureOpening;

        emp.FullName = dto.FullName.Trim();
        emp.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        await _auditService.LogTenantActivityAsync("UpdateEmployee", nameof(Employee), emp.Id.ToString(), null, new { emp.FullName, emp.Status });

        return await GetEmployeeByIdAsync(emp.Id);
    }

    public async Task DeleteEmployeeAsync(Guid id)
    {
        var tenantId = RequireTenantId();
        var emp = await _db.Employees
            .Include(e => e.AssignedAssets)
            .FirstOrDefaultAsync(e => e.Id == id && e.TenantId == tenantId);

        if (emp == null)
            throw new NotFoundException(nameof(Employee), id);

        if (emp.AssignedAssets.Any(a => a.Status == AssetStatus.Assigned))
            throw new ConflictException("Cannot deactivate employee with actively assigned hardware assets. Return assets first.");

        emp.IsDeleted = true;
        emp.DeletedAtUtc = DateTime.UtcNow;
        emp.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        await _auditService.LogTenantActivityAsync("SoftDeleteEmployee", nameof(Employee), emp.Id.ToString());
    }

    public async Task<CsvImportResult> ImportEmployeesCsvAsync(Stream csvStream)
    {
        var tenantId = RequireTenantId();
        using var reader = new StreamReader(csvStream, Encoding.UTF8, true);
        var errors = new List<string>();
        int total = 0, success = 0;

        string? header = await reader.ReadLineAsync();
        if (header == null)
            return new CsvImportResult(0, 0, 0, new List<string> { "CSV file is empty." });

        string[] headerParts;
        try
        {
            headerParts = ParseCsvLine(header);
        }
        catch (FormatException ex)
        {
            return new CsvImportResult(0, 0, 0, new List<string> { $"Invalid CSV header: {ex.Message}" });
        }

        var columns = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < headerParts.Length; index++)
        {
            var normalized = NormalizeCsvHeader(headerParts[index]);
            if (!columns.TryAdd(normalized, index))
                return new CsvImportResult(0, 0, 0, new List<string> { $"Duplicate CSV column '{headerParts[index].Trim()}'." });
        }

        bool HasColumn(params string[] names) =>
            names.Any(name => columns.ContainsKey(NormalizeCsvHeader(name)));

        if (!HasColumn("Employee Code", "EmployeeCode")
            || !HasColumn("Work email", "OfficialEmail", "Email")
            || !HasColumn("First name", "FirstName", "FullName"))
        {
            return new CsvImportResult(0, 0, 0, new List<string>
            {
                "CSV must include Employee Code, Work email, and either First name or FullName columns."
            });
        }

        var departments = await _db.Departments.Where(department => department.TenantId == tenantId).ToListAsync();
        var projects = await _db.Projects.Where(project => project.TenantId == tenantId).ToListAsync();
        int lineNum = 1;
        string? line;
        while ((line = await reader.ReadLineAsync()) != null)
        {
            lineNum++;
            if (string.IsNullOrWhiteSpace(line)) continue;
            total++;

            string[] parts;
            try
            {
                parts = ParseCsvLine(line);
            }
            catch (FormatException ex)
            {
                errors.Add($"Line {lineNum}: {ex.Message}");
                continue;
            }

            if (parts.All(string.IsNullOrWhiteSpace))
                continue;

            string GetValue(params string[] names)
            {
                foreach (var name in names)
                {
                    if (columns.TryGetValue(NormalizeCsvHeader(name), out var columnIndex) && columnIndex < parts.Length)
                        return parts[columnIndex].Trim();
                }

                return string.Empty;
            }

            var code = GetValue("Employee Code", "EmployeeCode");
            var email = GetValue("Work email", "OfficialEmail", "Email").ToLowerInvariant();
            var prefix = GetValue("Prefix");
            var firstName = GetValue("First name", "FirstName");
            var middleName = GetValue("Middle name", "MiddleName");
            var lastName = GetValue("Last name", "LastName");
            var legacyFullName = GetValue("FullName");
            var fullName = string.Join(' ', new[] { prefix, firstName, middleName, lastName }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
            if (string.IsNullOrWhiteSpace(fullName))
                fullName = legacyFullName;

            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(fullName))
            {
                errors.Add($"Line {lineNum}: Employee Code, Work email, and employee name are required.");
                continue;
            }

            var rowErrorCount = errors.Count;
            DateTime? ReadDate(string label, params string[] aliases)
            {
                var value = GetValue(new[] { label }.Concat(aliases).ToArray());
                if (string.IsNullOrWhiteSpace(value))
                    return null;
                if (TryParseEmployeeDate(value, out var parsed))
                    return parsed;

                errors.Add($"Line {lineNum}: '{label}' must be a valid date (use YYYY-MM-DD).");
                return null;
            }

            bool? ReadBoolean(string label)
            {
                var value = GetValue(label);
                if (string.IsNullOrWhiteSpace(value))
                    return null;
                if (TryParseCsvBoolean(value, out var parsed))
                    return parsed;

                errors.Add($"Line {lineNum}: '{label}' must be Yes/No or True/False.");
                return null;
            }

            var dateOfBirth = ReadDate("Date of birth", "DateOfBirth");
            var dateOfJoining = ReadDate("Date of joining", "DateOfJoining");
            var dateOfLeaving = ReadDate("Date of Leaving", "DateOfLeaving");
            var dateOfResignation = ReadDate("Date of Resignation", "DateOfResignation");
            var dateOfSettlement = ReadDate("Date of settlement", "DateOfSettlement");
            var dateOfConfirmation = ReadDate("Date of Confirmation", "DateOfConfirmation");
            var otherStatusDate = ReadDate("Other Status Date");
            var consideredForFutureOpening = ReadBoolean("Considered for future opening");
            if (errors.Count > rowErrorCount)
                continue;

            var departmentName = GetValue("Department", "DepartmentName");
            var department = departments.FirstOrDefault(item =>
                string.Equals(item.Name, departmentName, StringComparison.OrdinalIgnoreCase));
            var projectName = GetValue("Project");
            var project = projects.FirstOrDefault(item =>
                string.Equals(item.Name, projectName, StringComparison.OrdinalIgnoreCase));
            var branch = GetValue("Branch");
            var subBranch = GetValue("Sub branch", "SubBranch");
            var officeLocation = GetValue("OfficeLocation");
            if (string.IsNullOrWhiteSpace(officeLocation))
                officeLocation = string.Join(" / ", new[] { branch, subBranch }.Where(value => !string.IsNullOrWhiteSpace(value)));
            if (string.IsNullOrWhiteSpace(officeLocation))
                officeLocation = "HQ";

            var employmentStatusText = GetValue("Employment status", "EmploymentStatus", "Status");
            if (string.IsNullOrWhiteSpace(employmentStatusText))
                employmentStatusText = EmploymentStatus.Active.ToString();

            var exists = await _db.Employees.AnyAsync(e => e.TenantId == tenantId && (e.EmployeeCode == code || e.OfficialEmail == email));
            if (exists)
            {
                errors.Add($"Line {lineNum}: Employee with code '{code}' or email '{email}' already exists.");
                continue;
            }

            var employee = new Employee
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                EmployeeCode = code,
                FullName = fullName,
                OfficialEmail = email,
                Designation = GetValue("Designation"),
                DepartmentId = department?.Id,
                DepartmentName = TrimOrNull(departmentName),
                ProjectId = project?.Id,
                OfficeLocation = officeLocation,
                PhoneNumber = TrimOrNull(GetValue("Mobile number", "MobileNumber", "Phone")),
                Status = GetSystemEmploymentStatus(employmentStatusText),
                Prefix = TrimOrNull(prefix),
                FirstName = TrimOrNull(firstName),
                MiddleName = TrimOrNull(middleName),
                LastName = TrimOrNull(lastName),
                BiometricId = TrimOrNull(GetValue("Biometric Id", "BiometricId")),
                DateOfBirth = dateOfBirth,
                Gender = TrimOrNull(GetValue("Gender")),
                BloodGroup = TrimOrNull(GetValue("Blood group", "BloodGroup")),
                Nationality = TrimOrNull(GetValue("Nationality")),
                DateOfJoining = dateOfJoining,
                EmploymentType = TrimOrNull(GetValue("Employment type", "EmploymentType")),
                EmploymentStatusText = employmentStatusText,
                Company = TrimOrNull(GetValue("Company")),
                BusinessUnit = TrimOrNull(GetValue("Business Unit", "BusinessUnit")),
                SubDepartment = TrimOrNull(GetValue("Sub department", "SubDepartment")),
                Region = TrimOrNull(GetValue("Region")),
                Branch = TrimOrNull(branch),
                SubBranch = TrimOrNull(subBranch),
                JobRole = TrimOrNull(GetValue("Job Role", "JobRole")),
                Level = TrimOrNull(GetValue("Level")),
                SkillType = TrimOrNull(GetValue("Skill Type", "SkillType")),
                ReportingManagerName = TrimOrNull(GetValue("Reporting manager", "ReportingManager")),
                FunctionalManagerName = TrimOrNull(GetValue("Functional manager", "FunctionalManager")),
                DateOfLeaving = dateOfLeaving,
                DateOfResignation = dateOfResignation,
                DateOfSettlement = dateOfSettlement,
                DateOfConfirmation = dateOfConfirmation,
                EmployeeOtherStatusId = TrimOrNull(GetValue("Employee Other Status Id", "EmployeeOtherStatusId")),
                OtherStatusDate = otherStatusDate,
                OtherStatusRemarks = TrimOrNull(GetValue("Other Status Remarks", "OtherStatusRemarks")),
                ISDCode = TrimOrNull(GetValue("ISDcode", "ISDCode")),
                EmployeeSeparationReason = TrimOrNull(GetValue("Employee separation reason", "EmployeeSeparationReason")),
                OrganizationSeparationReason = TrimOrNull(GetValue("Organization separation reason", "OrganizationSeparationReason")),
                SettlementSeparationReason = TrimOrNull(GetValue("Settlement separation reason", "SettlementSeparationReason")),
                UniquePositionCode = TrimOrNull(GetValue("Unique position code", "UniquePositionCode")),
                OriginalUniquePositionCode = TrimOrNull(GetValue("Original unique position code", "OriginalUniquePositionCode")),
                ConsideredForFutureOpening = consideredForFutureOpening,
                BlacklistReason = TrimOrNull(GetValue("Blacklist reason", "BlacklistReason")),
                BlacklistComments = TrimOrNull(GetValue("Blacklist comments", "BlacklistComments")),
                CreatedAtUtc = DateTime.UtcNow
            };

            _db.Employees.Add(employee);
            success++;
        }

        if (success > 0)
        {
            await _db.SaveChangesAsync();
            await _auditService.LogTenantActivityAsync("CsvImportEmployees", nameof(Employee), null, null, new { imported = success });
        }

        return new CsvImportResult(total, success, total - success, errors);
    }

    public async Task<byte[]> ExportEmployeesCsvAsync()
    {
        var tenantId = RequireTenantId();
        var employees = await _db.Employees
            .Include(e => e.Department)
            .Include(e => e.Project)
            .Where(e => e.TenantId == tenantId)
            .OrderBy(e => e.EmployeeCode)
            .ToListAsync();

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", EmployeeCsvHeaders.Select(EscapeCsv)));
        var canViewSensitiveInfo = CanViewSensitiveEmployeeInfo();

        foreach (var e in employees)
        {
            var values = new string?[]
            {
                e.Prefix, e.FirstName, e.MiddleName, e.LastName, e.EmployeeCode,
                canViewSensitiveInfo ? e.BiometricId : null,
                canViewSensitiveInfo ? FormatCsvDate(e.DateOfBirth) : null,
                canViewSensitiveInfo ? e.Gender : null,
                canViewSensitiveInfo ? e.BloodGroup : null,
                canViewSensitiveInfo ? e.Nationality : null,
                canViewSensitiveInfo ? e.OfficialEmail : MaskEmail(e.OfficialEmail),
                canViewSensitiveInfo ? e.PhoneNumber : MaskPhone(e.PhoneNumber),
                canViewSensitiveInfo ? FormatCsvDate(e.DateOfJoining) : null,
                canViewSensitiveInfo ? e.EmploymentType : null,
                e.EmploymentStatusText ?? e.Status.ToString(),
                e.Company, e.BusinessUnit, e.Department?.Name ?? e.DepartmentName, e.SubDepartment,
                e.Designation, e.Region, e.Branch, e.SubBranch, e.JobRole, e.Level, e.SkillType,
                e.ReportingManagerName, e.FunctionalManagerName,
                canViewSensitiveInfo ? FormatCsvDate(e.DateOfLeaving) : null,
                canViewSensitiveInfo ? FormatCsvDate(e.DateOfResignation) : null,
                canViewSensitiveInfo ? FormatCsvDate(e.DateOfSettlement) : null,
                canViewSensitiveInfo ? FormatCsvDate(e.DateOfConfirmation) : null,
                canViewSensitiveInfo ? e.EmployeeOtherStatusId : null,
                canViewSensitiveInfo ? FormatCsvDate(e.OtherStatusDate) : null,
                canViewSensitiveInfo ? e.OtherStatusRemarks : null,
                canViewSensitiveInfo ? e.ISDCode : null,
                canViewSensitiveInfo ? e.EmployeeSeparationReason : null,
                canViewSensitiveInfo ? e.OrganizationSeparationReason : null,
                canViewSensitiveInfo ? e.SettlementSeparationReason : null,
                canViewSensitiveInfo ? e.UniquePositionCode : null,
                canViewSensitiveInfo ? e.OriginalUniquePositionCode : null,
                canViewSensitiveInfo ? FormatCsvBoolean(e.ConsideredForFutureOpening) : null,
                canViewSensitiveInfo ? e.BlacklistReason : null,
                canViewSensitiveInfo ? e.BlacklistComments : null,
                e.Project?.Name, e.OfficeLocation
            };
            sb.AppendLine(string.Join(",", values.Select(EscapeCsv)));
        }

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    public byte[] GetEmployeeCsvTemplate() =>
        Encoding.UTF8.GetBytes(string.Join(",", EmployeeCsvHeaders.Select(EscapeCsv)) + Environment.NewLine);

    private EmployeeDto MapDto(Employee e)
    {
        var isAuthorized = CanViewSensitiveEmployeeInfo();
        var phone = isAuthorized ? e.PhoneNumber : MaskPhone(e.PhoneNumber);
        var email = isAuthorized ? e.OfficialEmail : MaskEmail(e.OfficialEmail);

        return new(e.Id, e.EmployeeCode, e.FullName, email, e.Designation,
            e.DepartmentId, e.Department?.Name ?? e.DepartmentName, e.ProjectId, e.Project?.Name,
            e.OfficeLocation, e.Status, phone, e.AssignedAssets?.Count ?? 0,
            e.Prefix, e.FirstName, e.MiddleName, e.LastName,
            isAuthorized ? e.BiometricId : null,
            isAuthorized ? e.DateOfBirth : null,
            isAuthorized ? e.Gender : null,
            isAuthorized ? e.BloodGroup : null,
            isAuthorized ? e.Nationality : null,
            isAuthorized ? e.DateOfJoining : null,
            isAuthorized ? e.EmploymentType : null,
            e.EmploymentStatusText ?? e.Status.ToString(),
            e.Company, e.BusinessUnit, e.SubDepartment, e.Region, e.Branch, e.SubBranch, e.JobRole, e.Level, e.SkillType,
            e.ReportingManagerName, e.FunctionalManagerName,
            isAuthorized ? e.DateOfLeaving : null,
            isAuthorized ? e.DateOfResignation : null,
            isAuthorized ? e.DateOfSettlement : null,
            isAuthorized ? e.DateOfConfirmation : null,
            isAuthorized ? e.EmployeeOtherStatusId : null,
            isAuthorized ? e.OtherStatusDate : null,
            isAuthorized ? e.OtherStatusRemarks : null,
            isAuthorized ? e.ISDCode : null,
            isAuthorized ? e.EmployeeSeparationReason : null,
            isAuthorized ? e.OrganizationSeparationReason : null,
            isAuthorized ? e.SettlementSeparationReason : null,
            isAuthorized ? e.UniquePositionCode : null,
            isAuthorized ? e.OriginalUniquePositionCode : null,
            isAuthorized ? e.ConsideredForFutureOpening : null,
            isAuthorized ? e.BlacklistReason : null,
            isAuthorized ? e.BlacklistComments : null);
    }

    private bool CanViewSensitiveEmployeeInfo() =>
        _tenantContext.IsPlatformAdmin ||
        _tenantContext.CurrentTenantRole is null
            or TenantRole.TenantAdmin
            or TenantRole.ItManager
            or TenantRole.Director
            or TenantRole.Hr;

    private static EmploymentStatus GetSystemEmploymentStatus(string? value)
    {
        if (Enum.TryParse<EmploymentStatus>(value?.Replace(" ", string.Empty), true, out var status)
            && Enum.IsDefined(status))
            return status;

        return EmploymentStatus.Active;
    }

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NormalizeCsvHeader(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static string[] ParseCsvLine(string line)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];
            if (character == '"')
            {
                if (inQuotes && index + 1 < line.Length && line[index + 1] == '"')
                {
                    field.Append('"');
                    index++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (character == ',' && !inQuotes)
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else
            {
                field.Append(character);
            }
        }

        if (inQuotes)
            throw new FormatException("A quoted field was not closed.");

        fields.Add(field.ToString());
        return fields.ToArray();
    }

    private static bool TryParseEmployeeDate(string value, out DateTime date)
    {
        var formats = new[]
        {
            "yyyy-MM-dd", "yyyy/M/d", "yyyy/MM/dd", "d/M/yyyy", "dd/MM/yyyy",
            "M/d/yyyy", "MM/dd/yyyy", "d-M-yyyy", "dd-MM-yyyy", "d-MMM-yyyy", "dd-MMM-yyyy"
        };

        if (DateTime.TryParseExact(value, formats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out date)
            || DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out date))
        {
            date = date.Date;
            return true;
        }

        return false;
    }

    private static bool TryParseCsvBoolean(string value, out bool result)
    {
        switch (value.Trim().ToLowerInvariant())
        {
            case "yes":
            case "y":
            case "true":
            case "1":
                result = true;
                return true;
            case "no":
            case "n":
            case "false":
            case "0":
                result = false;
                return true;
            default:
                return bool.TryParse(value, out result);
        }
    }

    private static string? FormatCsvDate(DateTime? value) =>
        value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string? FormatCsvBoolean(bool? value) =>
        value?.ToString().ToLowerInvariant();

    private static string EscapeCsv(string? value) =>
        $"\"{(value ?? string.Empty).Replace("\"", "\"\"")}\"";

    private static string? MaskPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var trimmed = phone.Trim();
        if (trimmed.Length <= 4) return "****";
        return string.Concat(new string('*', trimmed.Length - 4), trimmed[^4..]);
    }

    private static string MaskEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@')) return "*****";
        var parts = email.Split('@');
        var name = parts[0];
        var maskedName = name.Length <= 2 ? name[0] + "***" : string.Concat(name.AsSpan(0, 1), "***", name.AsSpan(name.Length - 1, 1));
        return $"{maskedName}@{parts[1]}";
    }
}
