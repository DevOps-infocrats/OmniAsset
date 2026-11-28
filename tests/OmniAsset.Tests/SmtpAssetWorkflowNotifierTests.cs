using FluentAssertions;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using OmniAsset.Application.Common;
using OmniAsset.Infrastructure.Services;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace OmniAsset.Tests;

public class SmtpAssetWorkflowNotifierTests
{
    [Theory]
    [InlineData(465, true, SecureSocketOptions.SslOnConnect)]
    [InlineData(587, true, SecureSocketOptions.StartTls)]
    [InlineData(465, false, SecureSocketOptions.None)]
    public void ResolveSecureSocketOptions_UsesConfiguredTlsMode(
        int port,
        bool enableSsl,
        SecureSocketOptions expected)
    {
        SmtpAssetWorkflowNotifier.ResolveSecureSocketOptions(port, enableSsl).Should().Be(expected);
    }

    [Fact]
    public async Task SendAssignmentConfirmationAsync_ReportsWhenServerDoesNotOfferStartTls()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var smtpServer = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII);
            using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };

            await writer.WriteLineAsync("220 test SMTP server");
            await reader.ReadLineAsync();
            await writer.WriteLineAsync("250-test SMTP server");
            await writer.WriteLineAsync("250 SIZE 1024");
            await reader.ReadLineAsync();
        });

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AssetWorkflow:Smtp:Host"] = "127.0.0.1",
                ["AssetWorkflow:Smtp:Port"] = port.ToString(),
                ["AssetWorkflow:Smtp:EnableSsl"] = "true",
                ["AssetWorkflow:Smtp:From"] = "assets@example.com"
            })
            .Build();
        var notifier = new SmtpAssetWorkflowNotifier(configuration);

        var exception = await Assert.ThrowsAsync<EmailDeliveryException>(() =>
            notifier.SendAssignmentConfirmationAsync(
                "employee@example.com",
                "Employee",
                "ASSET-001",
                "Laptop",
                "token"));

        exception.Message.Should().Contain("does not support the configured TLS mode");
        exception.InnerException.Should().BeOfType<NotSupportedException>();
        await smtpServer;
    }
}
