using System.Net;
using System.IO;
using System.Net.Sockets;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;
using OmniAsset.Application.Common;

namespace OmniAsset.Infrastructure.Services;

public sealed class SmtpAssetWorkflowNotifier : IAssetWorkflowNotifier
{
    private readonly IConfiguration _configuration;

    public SmtpAssetWorkflowNotifier(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public Task SendAssignmentConfirmationAsync(
        string recipient, string employeeName, string assetTag, string assetDescription, string token) =>
        SendAsync(
            recipient,
            $"Confirm asset assignment: {assetTag}",
            $"<p>Hello {Encode(employeeName)},</p><p>Please confirm whether you received <strong>{Encode(assetDescription)}</strong> (asset {Encode(assetTag)}).</p>" +
            $"<p><a href=\"{ActionUrl("asset-assignment", token, "accepted")}\">Accept assignment</a></p>" +
            $"<p><a href=\"{ActionUrl("asset-assignment", token, "declined")}\">Decline assignment</a></p>");

    public Task SendReturnFormAsync(
        string recipient, string employeeName, string assetTag, string assetDescription, string token) =>
        SendAsync(
            recipient,
            $"Asset return instructions: {assetTag}",
            $"<p>Hello {Encode(employeeName)},</p><p>When you return <strong>{Encode(assetDescription)}</strong> (asset {Encode(assetTag)}), submit its condition and return notes here:</p>" +
            $"<p><a href=\"{ActionUrl("asset-return", token)}\">Report asset return</a></p>");

    public Task SendReturnReportReceivedAsync(
        string recipient, string employeeName, string assetTag, string condition, string? remarks) =>
        SendAsync(
            recipient,
            $"Asset return report received: {assetTag}",
            $"<p>Hello {Encode(employeeName)},</p><p>Your return report for asset <strong>{Encode(assetTag)}</strong> was received. Reported condition: {Encode(condition)}.</p><p>{Encode(remarks ?? "No additional notes.")}</p><p>IT will inspect and confirm the return.</p>");

    public Task SendReturnReportedToAdministratorAsync(
        string recipient, string employeeName, string assetTag, string condition, string? remarks) =>
        SendAsync(
            recipient,
            $"Asset return requires inspection: {assetTag}",
            $"<p>{Encode(employeeName)} reported a return for asset <strong>{Encode(assetTag)}</strong>.</p><p>Reported condition: {Encode(condition)}.</p><p>{Encode(remarks ?? "No additional notes.")}</p><p>Review and confirm the return in OmniAsset.</p>");

    public Task SendReturnCompletedAsync(
        string recipient, string employeeName, string assetTag, string condition, string? remarks) =>
        SendAsync(
            recipient,
            $"Asset return confirmed: {assetTag}",
            $"<p>Hello {Encode(employeeName)},</p><p>IT has confirmed the return of asset <strong>{Encode(assetTag)}</strong>. Recorded condition: {Encode(condition)}.</p><p>{Encode(remarks ?? "No additional notes.")}</p>");

    private string ActionUrl(string path, string token, string? decision = null)
    {
        var baseUrl = _configuration["AssetWorkflow:FrontendBaseUrl"]?.TrimEnd('/')
            ?? "http://localhost:4200";
        var url = $"{baseUrl}/{path}?token={Uri.EscapeDataString(token)}";
        return decision == null ? url : $"{url}&decision={Uri.EscapeDataString(decision)}";
    }

    private async Task SendAsync(string recipient, string subject, string htmlBody)
    {
        var host = _configuration["AssetWorkflow:Smtp:Host"];
        var from = _configuration["AssetWorkflow:Smtp:From"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
            throw new EmailDeliveryException(
                "Asset workflow email is not configured. Set AssetWorkflow:Smtp:Host and AssetWorkflow:Smtp:From.",
                new InvalidOperationException("SMTP host or sender address is missing."));

        var username = _configuration["AssetWorkflow:Smtp:Username"];
        var password = _configuration["AssetWorkflow:Smtp:Password"];
        if (string.IsNullOrWhiteSpace(username) != string.IsNullOrWhiteSpace(password))
            throw new EmailDeliveryException(
                "Configure both AssetWorkflow:Smtp:Username and Password, or neither.",
                new InvalidOperationException("SMTP credentials are incomplete."));

        var port = int.TryParse(_configuration["AssetWorkflow:Smtp:Port"], out var configuredPort) ? configuredPort : 587;
        var enableSsl = !bool.TryParse(_configuration["AssetWorkflow:Smtp:EnableSsl"], out var configuredSsl) || configuredSsl;

        try
        {
            var message = new MimeMessage();
            message.From.Add(MailboxAddress.Parse(from));
            message.To.Add(MailboxAddress.Parse(recipient));
            message.Subject = subject;
            message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

            using var client = new SmtpClient();
            var secureSocketOptions = ResolveSecureSocketOptions(port, enableSsl);
            await client.ConnectAsync(host, port, secureSocketOptions);

            if (!string.IsNullOrWhiteSpace(username) && !string.IsNullOrWhiteSpace(password))
                await client.AuthenticateAsync(username, password);

            await client.SendAsync(message);
            await client.DisconnectAsync(true);
        }
        catch (NotSupportedException ex) when (enableSsl)
        {
            throw new EmailDeliveryException(
                $"The SMTP server '{host}' on port {port} does not support the configured TLS mode. Enable STARTTLS on port 587 or configure an implicit-TLS endpoint, typically port 465.",
                ex);
        }
        catch (Exception ex) when (ex is SmtpProtocolException or SmtpCommandException or MailKit.Security.AuthenticationException or SocketException or IOException or FormatException or InvalidOperationException or ParseException)
        {
            throw new EmailDeliveryException($"Could not send asset workflow email to '{recipient}'.", ex);
        }
    }

    internal static SecureSocketOptions ResolveSecureSocketOptions(int port, bool enableSsl) =>
        !enableSsl
            ? SecureSocketOptions.None
            : port == 465
                ? SecureSocketOptions.SslOnConnect
                : SecureSocketOptions.StartTls;

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
