using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Api.Controllers;

[ApiController]
[Route("api/v1/employees")]
[Authorize]
public class EmployeesController : ControllerBase
{
    private readonly IEmployeeService _employeeService;
    private readonly IChangeApprovalService _changeApprovalService;
    private readonly ITenantContext _tenantContext;

    public EmployeesController(
        IEmployeeService employeeService,
        IChangeApprovalService changeApprovalService,
        ITenantContext tenantContext)
    {
        _employeeService = employeeService;
        _changeApprovalService = changeApprovalService;
        _tenantContext = tenantContext;
    }

    [HttpGet]
    [ProducesResponseType(typeof(List<EmployeeDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetEmployees(
        [FromQuery] string? search,
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? projectId,
        [FromQuery] EmploymentStatus? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
    {
        var list = await _employeeService.GetEmployeesAsync(search, departmentId, projectId, status, page, pageSize);
        var total = await _employeeService.GetEmployeeCountAsync(search, departmentId, projectId, status);
        return Ok(new { data = list, total, page, pageSize });
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(EmployeeDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetEmployeeById(Guid id)
    {
        var result = await _employeeService.GetEmployeeByIdAsync(id);
        return Ok(result);
    }

    [HttpPost]
    [ProducesResponseType(typeof(EmployeeDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateEmployee([FromBody] CreateEmployeeDto dto)
    {
        var result = await _employeeService.CreateEmployeeAsync(dto);
        return CreatedAtAction(nameof(GetEmployeeById), new { id = result.Id }, result);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(EmployeeDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ChangeRequestReceiptDto), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> UpdateEmployee(Guid id, [FromBody] UpdateEmployeeDto dto)
    {
        if (CanApplyEmployeeChangesDirectly())
            return Ok(await _employeeService.UpdateEmployeeAsync(id, dto));

        var request = await _changeApprovalService.RequestEmployeeUpdateAsync(id, dto);
        return Accepted(request);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ChangeRequestReceiptDto), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> DeleteEmployee(Guid id)
    {
        if (CanApplyEmployeeChangesDirectly())
        {
            await _employeeService.DeleteEmployeeAsync(id);
            return NoContent();
        }

        var request = await _changeApprovalService.RequestEmployeeDeleteAsync(id);
        return Accepted(request);
    }

    private bool CanApplyEmployeeChangesDirectly() =>
        _tenantContext.IsPlatformAdmin ||
        _tenantContext.CurrentTenantRole is TenantRole.TenantAdmin or TenantRole.ItManager;

    [HttpPost("import-csv")]
    public async Task<IActionResult> ImportCsv(IFormFile file)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { error = "Please provide a valid CSV file." });

        using var stream = file.OpenReadStream();
        var result = await _employeeService.ImportEmployeesCsvAsync(stream);
        return Ok(result);
    }

    [HttpGet("export-csv")]
    public async Task<IActionResult> ExportCsv()
    {
        var bytes = await _employeeService.ExportEmployeesCsvAsync();
        return File(bytes, "text/csv", $"employees_{DateTime.UtcNow:yyyyMMddHHmmss}.csv");
    }

    [HttpGet("csv-template")]
    public IActionResult GetCsvTemplate()
    {
        var bytes = _employeeService.GetEmployeeCsvTemplate();
        return File(bytes, "text/csv", "employee_import_template.csv");
    }
}
