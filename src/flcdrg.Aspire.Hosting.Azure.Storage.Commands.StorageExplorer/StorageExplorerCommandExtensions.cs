using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using flcdrg.Aspire.Hosting.Azure.Storage.Commands.StorageExplorer;

namespace Aspire.Hosting;

/// <summary>Registers commands for opening storage resources in Azure Storage Explorer.</summary>
public static class StorageExplorerCommandExtensions
{
    /// <summary>Adds a command to open a storage account.</summary>
    public static IResourceBuilder<AzureStorageResource> WithStorageExplorerCommand(
        this IResourceBuilder<AzureStorageResource> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return Register(builder, builder.Resource, null, null, null);
    }

    /// <summary>Adds a command to open a blob container.</summary>
    public static IResourceBuilder<AzureBlobStorageContainerResource> WithStorageExplorerCommand(
        this IResourceBuilder<AzureBlobStorageContainerResource> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return Register(builder, builder.Resource.Parent.Parent, StorageTarget.BlobContainer,
            builder.Resource.BlobContainerName, builder.Resource.Parent.ConnectionStringExpression);
    }

    /// <summary>Adds a command to open a queue.</summary>
    public static IResourceBuilder<AzureQueueStorageQueueResource> WithStorageExplorerCommand(
        this IResourceBuilder<AzureQueueStorageQueueResource> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return Register(builder, builder.Resource.Parent.Parent, StorageTarget.Queue,
            builder.Resource.QueueName, builder.Resource.Parent.ConnectionStringExpression);
    }

    /// <summary>Adds a command to open a named table. The name is supplied when invoking the command.</summary>
    public static IResourceBuilder<AzureTableStorageResource> WithStorageExplorerCommand(
        this IResourceBuilder<AzureTableStorageResource> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return Register(builder, builder.Resource.Parent, StorageTarget.Table, null,
            builder.Resource.ConnectionStringExpression);
    }

    private static IResourceBuilder<T> Register<T>(IResourceBuilder<T> builder, AzureStorageResource account,
        StorageTarget? target, string? name, ReferenceExpression? connectionString)
        where T : IResource
    {
        var options = new CommandOptions
        {
            Description = "Open this storage resource in Azure Storage Explorer on the AppHost machine.",
            IconName = "Open",
            Arguments = target == StorageTarget.Table
                ? [new InteractionInput { Name = "table-name", Label = "Table name", InputType = InputType.Text, Required = true }]
                : []
        };
        var handler = new StorageExplorerCommand(account, target, name, connectionString, new DesktopLauncher());
        return builder.WithCommand("open-storage-explorer", "Open in Storage Explorer", handler.ExecuteAsync, options);
    }
}
