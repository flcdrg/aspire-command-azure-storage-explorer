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
        Assert.Empty(tableCommand.Arguments);
    }

    [Fact]
    public void Registration_AzureTableRequiresName()
    {
        var app = DistributedApplication.CreateBuilder();
        var tables = app.AddAzureStorage("storage").AddTables("tables").WithStorageExplorerCommand();
        var command = Assert.Single(tables.Resource.Annotations.OfType<ResourceCommandAnnotation>());
        Assert.True(Assert.Single(command.Arguments, a => a.Name == "table-name").Required);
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
    [InlineData(null)]
    [InlineData(StorageTarget.BlobContainer)]
    [InlineData(StorageTarget.Queue)]
    [InlineData(StorageTarget.Table)]
    internal async Task EmulatorCommand_ReturnsAllocatedPortsInImmediatelyDisplayedResult(StorageTarget? target)
    {
        var app = DistributedApplication.CreateBuilder();
        var account = app.AddAzureStorage("storage").RunAsEmulator().Resource;
        Allocate(account, "blob", 31000);
        Allocate(account, "queue", 31001);
        Allocate(account, "table", 31002);
        var launcher = new FakeLauncher();
        var command = new StorageExplorerCommand(account, target, "example", launcher);
        var result = await command.ExecuteAsync(Context());
        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.True(result.Data.DisplayImmediately);
        Assert.Equal(CommandResultFormat.Text, result.Data.Format);
        Assert.Contains("Blob:  31000", result.Data.Value);
        Assert.Contains("Queue: 31001", result.Data.Value);
        Assert.Contains("Table: 31002", result.Data.Value);
        Assert.Contains("Local storage emulator", result.Data.Value);
        Assert.Null(launcher.Link);
    }

    [Fact]
    public async Task EmulatorCommand_UnallocatedEndpointReturnsActionableFailure()
    {
        var app = DistributedApplication.CreateBuilder();
        var account = app.AddAzureStorage("storage").RunAsEmulator().Resource;
        var launcher = new FakeLauncher();
        var command = new StorageExplorerCommand(account, null, null, launcher);
        var result = await command.ExecuteAsync(Context());
        Assert.False(result.Success);
        Assert.Contains("ports are unavailable", result.Message);
        Assert.Null(launcher.Link);
    }

    [Fact]
    public async Task AzureAccountCommand_ResolvesAccountIdAndLaunchesAccountLink()
    {
        var app = DistributedApplication.CreateBuilder();
        var account = app.AddAzureStorage("storage").Resource;
        account.Outputs[account.Id.Name] = AccountId;
        account.ProvisioningTaskCompletionSource = new();
        account.ProvisioningTaskCompletionSource.SetResult();
        var launcher = new FakeLauncher();
        var command = new StorageExplorerCommand(account, null, null, launcher);

        var result = await command.ExecuteAsync(Context());

        Assert.True(result.Success);
        Assert.Equal("Storage Explorer launch requested on the AppHost machine; navigation is not confirmed.", result.Message);
        Assert.Equal("storageexplorer://?v=1&accountid=%2Fsubscriptions%2Fsub-123%2FresourceGroups%2Fdemo%2Fproviders%2FMicrosoft.Storage%2FstorageAccounts%2Fexample&subscriptionid=sub-123",
            launcher.Link);
    }

    [Theory]
    [InlineData(StorageTarget.BlobContainer, "Azure.BlobContainer")]
    [InlineData(StorageTarget.Queue, "Azure.Queue")]
    [InlineData(StorageTarget.Table, "Azure.Table")]
    internal async Task AzureChildCommand_ResolvesAccountIdAndLaunchesChildLink(StorageTarget target, string expectedType)
    {
        var app = DistributedApplication.CreateBuilder();
        var account = app.AddAzureStorage("storage").Resource;
        account.Outputs[account.Id.Name] = AccountId;
        account.ProvisioningTaskCompletionSource = new();
        account.ProvisioningTaskCompletionSource.SetResult();
        var launcher = new FakeLauncher();
        var command = new StorageExplorerCommand(account, target, "child + space", launcher);
        var context = Context(target == StorageTarget.Table ? "table + space" : null);

        var result = await command.ExecuteAsync(context);

        Assert.True(result.Success);
        Assert.Equal("Storage Explorer launch requested on the AppHost machine; navigation is not confirmed.", result.Message);
        var expectedName = target == StorageTarget.Table ? "table%20%2B%20space" : "child%20%2B%20space";
        Assert.Equal("storageexplorer://?v=1&accountid=%2Fsubscriptions%2Fsub-123%2FresourceGroups%2Fdemo%2Fproviders%2FMicrosoft.Storage%2FstorageAccounts%2Fexample&subscriptionid=sub-123"
            + $"&resourcetype={expectedType}&resourcename={expectedName}", launcher.Link);
    }

    [Fact]
    public async Task AzureTableCommand_RejectsMissingNameWithoutLaunching()
    {
        var app = DistributedApplication.CreateBuilder();
        var account = app.AddAzureStorage("storage").Resource;
        var launcher = new FakeLauncher();
        var command = new StorageExplorerCommand(account, StorageTarget.Table, null, launcher);
        var result = await command.ExecuteAsync(Context());
        Assert.False(result.Success);
        Assert.Contains("name is required", result.Message);
        Assert.Null(launcher.Link);
    }

    private static void Allocate(global::Aspire.Hosting.Azure.AzureStorageResource account, string name, int port)
    {
        var endpoint = Assert.Single(account.Annotations.OfType<EndpointAnnotation>(), e => e.Name == name);
#pragma warning disable CS0618
        endpoint.AllocatedEndpoint = new AllocatedEndpoint(endpoint, "localhost", port);
#pragma warning restore CS0618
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
        public string? Link { get; private set; }

        public void OpenLink(string link) => Link = link;
    }
}
