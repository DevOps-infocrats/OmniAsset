using OmniAsset.Application.Common;

namespace OmniAsset.Tests.TestHelpers;

public sealed class FakeAssetWorkflowNotifier : IAssetWorkflowNotifier
{
    public string? AssignmentToken { get; private set; }
    public string? ReturnToken { get; private set; }
    public Exception? AssignmentException { get; set; }
    public int AssignmentSendCount { get; private set; }

    public Task SendAssignmentConfirmationAsync(
        string recipient, string employeeName, string assetTag, string assetDescription, string token)
    {
        AssignmentSendCount++;
        if (AssignmentException != null)
            return Task.FromException(AssignmentException);

        AssignmentToken = token;
        return Task.CompletedTask;
    }

    public Task SendReturnFormAsync(
        string recipient, string employeeName, string assetTag, string assetDescription, string token)
    {
        ReturnToken = token;
        return Task.CompletedTask;
    }

    public Task SendReturnReportReceivedAsync(string recipient, string employeeName, string assetTag, string condition, string? remarks) =>
        Task.CompletedTask;

    public Task SendReturnReportedToAdministratorAsync(string recipient, string employeeName, string assetTag, string condition, string? remarks) =>
        Task.CompletedTask;

    public Task SendReturnCompletedAsync(string recipient, string employeeName, string assetTag, string condition, string? remarks) =>
        Task.CompletedTask;
}
