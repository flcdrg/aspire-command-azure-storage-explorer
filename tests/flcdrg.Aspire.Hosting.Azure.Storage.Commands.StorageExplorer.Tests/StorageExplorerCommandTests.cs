using System.ComponentModel;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using flcdrg.Aspire.Hosting.Azure.Storage.Commands.StorageExplorer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace flcdrg.Aspire.Hosting.Azure.Storage.Commands.StorageExplorer.Tests;

public class StorageExplorerCommandTests
{
    private const string AccountId = "/subscriptions/sub-123/resourceGroups/demo/providers/Microsoft.Storage/storageAccounts/example";
    private const string EmulatorConnection =
        "DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;" +
        "AccountKey=Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==;" +
        "BlobEndpoint=http://127.0.0.1:31000/devstoreaccount1;" +
        "QueueEndpoint=http://127.0.0.1:31001/devstoreaccount1;" +
        "TableEndpoint=http://127.0.0.1:31002/devstoreaccount1;";

    [Fact]
    public void Registration_AddsCommandsToEachSupportedResource()
    {
        var app = DistributedApplication.CreateBuilder();
        var storage = app.AddAzureStorage("storage").RunAsEmulator();
        var container = storage.AddBlobContainer("logical-container", "real-container");
        var queue = storage.AddQueue("logical-queue", "real-queue");
        var tables = storage.AddTables("tables");

        Assert.Same(storage, storage.WithStorageExplorerCommand());
        Assert.Same(container, container.WithStorageExplorerCommand());
        Assert.Same(queue, queue.WithStorageExplorerCommand());
        Assert.Same(tables, tables.WithStorageExplorerCommand());
        Assert.All(new IResource[] { storage.Resource, container.Resource, queue.Resource, tables.Resource },
            resource => Assert.Single(resource.Annotations.OfType<ResourceCommandAnnotation>(), c => c.Name == "open-storage-explorer"));
        var tableCommand = Assert.Single(tables.Resource.Annotations.OfType<ResourceCommandAnnotation>());
        Assert.True(Assert.Single(tableCommand.Arguments, a => a.Name == "table-name").Required);
    }

    [Theory]
    [InlineData(StorageTarget.BlobContainer, "Azure.BlobContainer")]
    [InlineData(StorageTarget.Queue, "Azure.Queue")]
    [InlineData(StorageTarget.Table, "Azure.Table")]
    internal void AzureLink_UsesAccountIdAndEncodedResourceName(StorageTarget target, string expectedType)
    {
        var link = StorageExplorerLinks.Azure(AccountId, target, "name + space");
        Assert.StartsWith("storageexplorer://?v=1&accountid=%2Fsubscriptions%2Fsub-123", link);
        Assert.Contains("&subscriptionid=sub-123", link);
        Assert.Contains("&resourcetype=" + expectedType, link);
        Assert.EndsWith("&resourcename=name%20%2B%20space", link);
    }

    [Fact]
    public void AzureLink_AccountHasNoChildParameters()
    {
        var link = StorageExplorerLinks.Azure(AccountId, null, null);
        Assert.Contains("&subscriptionid=sub-123", link);
        Assert.DoesNotContain("resourcetype", link);
        Assert.DoesNotContain("resourcename", link);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/subscriptions/id/resourceGroups/rg/providers/Microsoft.Storage/storageAccounts")]
    [InlineData("/subscriptions/id/resourceGroups/rg/providers/Microsoft.Compute/storageAccounts/name")]
    public void AzureLink_InvalidAccountIdIsRejected(string id) =>
        Assert.Throws<ArgumentException>(() => StorageExplorerLinks.Azure(id, null, null));

    [Theory]
    [InlineData(StorageTarget.BlobContainer, 31000, "/devstoreaccount1/container", "sp=rl")]
    [InlineData(StorageTarget.Queue, 31001, "/devstoreaccount1/container", "sp=r")]
    [InlineData(StorageTarget.Table, 31002, "/devstoreaccount1/container", "sp=r")]
    internal void EmulatorLink_PreservesEndpointAndSignsTarget(StorageTarget target, int port, string path, string permissions)
    {
        var now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var uri = new Uri(StorageExplorerLinks.Emulator(EmulatorConnection, target, "container", now));
        Assert.Equal("storageexplorer", uri.Scheme);
        Assert.Equal("127.0.0.1", uri.Host);
        Assert.Equal(port, uri.Port);
        Assert.Equal(path, uri.AbsolutePath);
        Assert.Contains(permissions, uri.Query);
        Assert.Contains("sig=", uri.Query);
        Assert.Contains("se=2026-01-01T00%3A15%3A00Z", uri.Query, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task EmulatorAccount_OpensApplicationAndExplainsManualConnection()
    {
        var app = DistributedApplication.CreateBuilder();
        var account = app.AddAzureStorage("storage").RunAsEmulator().Resource;
        var launcher = new FakeLauncher();
        var command = new StorageExplorerCommand(account, null, null, null, launcher);
        var result = await command.ExecuteAsync(Context());
        Assert.True(result.Success);
        Assert.True(launcher.ApplicationOpened);
        Assert.Contains("manually", result.Message);
        Assert.Null(launcher.Link);
    }

    [Fact]
    public async Task TableCommand_RejectsMissingNameWithoutLaunching()
    {
        var app = DistributedApplication.CreateBuilder();
        var account = app.AddAzureStorage("storage").RunAsEmulator().Resource;
        var launcher = new FakeLauncher();
        var command = new StorageExplorerCommand(account, StorageTarget.Table, null, null, launcher);
        var result = await command.ExecuteAsync(Context());
        Assert.False(result.Success);
        Assert.Contains("name is required", result.Message);
        Assert.Null(launcher.Link);
    }

    [Fact]
    public async Task LaunchFailure_DoesNotExposeExceptionMessage()
    {
        var app = DistributedApplication.CreateBuilder();
        var account = app.AddAzureStorage("storage").RunAsEmulator().Resource;
        var launcher = new FakeLauncher { Fail = true };
        var command = new StorageExplorerCommand(account, null, null, null, launcher);
        var result = await command.ExecuteAsync(Context());
        Assert.False(result.Success);
        Assert.Contains("Could not", result.Message);
        Assert.DoesNotContain("sensitive-data", result.Message);
    }

    [Fact]
    public async Task EmulatorTableCommand_UsesSuppliedNameAndRequestsLaunch()
    {
        var app = DistributedApplication.CreateBuilder();
        var account = app.AddAzureStorage("storage").RunAsEmulator().Resource;
        var launcher = new FakeLauncher();
        var command = new StorageExplorerCommand(account, StorageTarget.Table, null,
            ReferenceExpression.Create($"{EmulatorConnection}"), launcher);
        var result = await command.ExecuteAsync(Context("Products"));
        Assert.True(result.Success);
        Assert.NotNull(launcher.Link);
        Assert.Contains("/devstoreaccount1/Products?", launcher.Link);
        Assert.Contains("navigation is not confirmed", result.Message);
        Assert.DoesNotContain("sig=", result.Message);
    }

    [Fact]
    public async Task EmulatorCommand_InvalidConnectionDoesNotExposeCredentials()
    {
        var app = DistributedApplication.CreateBuilder();
        var account = app.AddAzureStorage("storage").RunAsEmulator().Resource;
        var launcher = new FakeLauncher();
        var command = new StorageExplorerCommand(account, StorageTarget.Queue, "queue",
            ReferenceExpression.Create($"AccountKey={"sensitive-data"}"), launcher);
        var result = await command.ExecuteAsync(Context());
        Assert.False(result.Success);
        Assert.DoesNotContain("sensitive-data", result.Message);
        Assert.Null(launcher.Link);
    }

    private static ExecuteCommandContext Context(string? tableName = null) => new()
    {
        Services = new ServiceCollection().BuildServiceProvider(),
        ResourceName = "storage",
        CancellationToken = CancellationToken.None,
        Logger = NullLogger.Instance,
        Arguments = new InteractionInputCollection(tableName is null ? [] :
            [new InteractionInput { Name = "table-name", InputType = InputType.Text, Value = tableName }])
    };

    private sealed class FakeLauncher : IDesktopLauncher
    {
        public bool ApplicationOpened { get; private set; }
        public string? Link { get; private set; }
        public bool Fail { get; init; }

        public void OpenLink(string link) => Link = link;

        public void OpenApplication()
        {
            if (Fail) throw new Win32Exception("sensitive-data");
            ApplicationOpened = true;
        }
    }
}
