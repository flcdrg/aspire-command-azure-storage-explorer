using System.ComponentModel;
using System.Diagnostics;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Azure.Data.Tables;
using Azure.Data.Tables.Sas;
using Azure.Storage.Blobs;
using Azure.Storage.Queues;
using Azure.Storage.Sas;

namespace flcdrg.Aspire.Hosting.Azure.Storage.Commands.StorageExplorer;

internal enum StorageTarget { BlobContainer, Queue, Table }

internal sealed class StorageExplorerCommand(
    AzureStorageResource account,
    StorageTarget? target,
    string? name,
    ReferenceExpression? connectionString,
    IDesktopLauncher launcher)
{
    public async Task<ExecuteCommandResult> ExecuteAsync(ExecuteCommandContext context)
    {
        var resourceName = target == StorageTarget.Table
            ? context.Arguments.TryGetByName("table-name", out var input) ? input.Value : null
            : name;
        if (target is not null && string.IsNullOrWhiteSpace(resourceName))
        {
            return CommandResults.Failure("A storage resource name is required.");
        }

        try
        {
            if (account.IsEmulator && target is null)
            {
                launcher.OpenApplication();
                return CommandResults.Success("Storage Explorer launch requested on the AppHost machine. Connect to the emulator manually using its host ports.");
            }

            string link;
            if (account.IsEmulator)
            {
                var connection = await connectionString!.GetValueAsync(context.CancellationToken).ConfigureAwait(false);
                if (string.IsNullOrEmpty(connection))
                {
                    return CommandResults.Failure("The emulator connection information is unavailable.");
                }
                link = StorageExplorerLinks.Emulator(connection, target!.Value, resourceName!, DateTimeOffset.UtcNow);
            }
            else
            {
                var id = await account.Id.GetValueAsync(context.CancellationToken).ConfigureAwait(false);
                if (string.IsNullOrEmpty(id))
                {
                    return CommandResults.Failure("The Azure storage account resource ID is unavailable.");
                }
                link = StorageExplorerLinks.Azure(id, target, resourceName);
            }

            launcher.OpenLink(link);
            return CommandResults.Success("Storage Explorer launch requested on the AppHost machine; navigation is not confirmed.");
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
        {
            return CommandResults.Canceled();
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or InvalidOperationException or Win32Exception or IOException or NotSupportedException)
        {
            // Exception messages can contain connection strings or SAS links.
            return CommandResults.Failure("Could not prepare or launch Storage Explorer. Check that the resource is ready and the desktop application or protocol handler is installed.");
        }
    }
}

internal static class StorageExplorerLinks
{
    internal static string Azure(string accountId, StorageTarget? target, string? name)
    {
        var parts = accountId.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 8 || !parts[0].Equals("subscriptions", StringComparison.OrdinalIgnoreCase)
            || !parts[2].Equals("resourceGroups", StringComparison.OrdinalIgnoreCase)
            || !parts[4].Equals("providers", StringComparison.OrdinalIgnoreCase)
            || !parts[5].Equals("Microsoft.Storage", StringComparison.OrdinalIgnoreCase)
            || !parts[6].Equals("storageAccounts", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Invalid storage account resource ID.", nameof(accountId));
        }

        var link = $"storageexplorer://?v=1&accountid={Uri.EscapeDataString(accountId)}&subscriptionid={Uri.EscapeDataString(parts[1])}";
        if (target is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            var type = target switch
            {
                StorageTarget.BlobContainer => "Azure.BlobContainer",
                StorageTarget.Queue => "Azure.Queue",
                StorageTarget.Table => "Azure.Table",
                _ => throw new ArgumentOutOfRangeException(nameof(target))
            };
            link += $"&resourcetype={type}&resourcename={Uri.EscapeDataString(name)}";
        }
        return link;
    }

    internal static string Emulator(string connection, StorageTarget target, string name, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var expiry = now.AddMinutes(15);
        Uri sas = target switch
        {
            StorageTarget.BlobContainer => new BlobServiceClient(connection).GetBlobContainerClient(name)
                .GenerateSasUri(BlobContainerSasPermissions.Read | BlobContainerSasPermissions.List, expiry),
            StorageTarget.Queue => new QueueServiceClient(connection).GetQueueClient(name)
                .GenerateSasUri(QueueSasPermissions.Read, expiry),
            StorageTarget.Table => new TableClient(connection, name)
                .GenerateSasUri(TableSasPermissions.Read, expiry),
            _ => throw new ArgumentOutOfRangeException(nameof(target))
        };
        return new UriBuilder(sas) { Scheme = "storageexplorer" }.Uri.AbsoluteUri;
    }
}

internal interface IDesktopLauncher
{
    void OpenLink(string link);
    void OpenApplication();
}

internal sealed class DesktopLauncher : IDesktopLauncher
{
    public void OpenLink(string link)
    {
        if (OperatingSystem.IsWindows())
        {
            Start(new ProcessStartInfo(link) { UseShellExecute = true });
            return;
        }

        var executable = OperatingSystem.IsMacOS() ? "open"
            : OperatingSystem.IsLinux() ? "xdg-open"
            : throw new PlatformNotSupportedException();
        var start = new ProcessStartInfo(executable)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.ArgumentList.Add(link);
        Start(start);
    }

    public void OpenApplication()
    {
        ProcessStartInfo start;
        if (OperatingSystem.IsMacOS())
        {
            start = new ProcessStartInfo("open");
            start.ArgumentList.Add("-a");
            start.ArgumentList.Add("Microsoft Azure Storage Explorer");
        }
        else if (OperatingSystem.IsWindows())
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "Microsoft Azure Storage Explorer", "StorageExplorer.exe");
            var machinePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Microsoft Azure Storage Explorer", "StorageExplorer.exe");
            start = new ProcessStartInfo(File.Exists(path) ? path : machinePath) { UseShellExecute = true };
        }
        else if (OperatingSystem.IsLinux())
        {
            start = new ProcessStartInfo("storage-explorer");
        }
        else
        {
            throw new PlatformNotSupportedException();
        }
        Start(start);
    }

    private static void Start(ProcessStartInfo start)
    {
        using var process = Process.Start(start) ?? throw new InvalidOperationException("The desktop launcher did not start.");
        if (start.RedirectStandardOutput)
        {
            _ = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
        }
        if (process.WaitForExit(2000) && process.ExitCode != 0)
        {
            throw new InvalidOperationException("The desktop launcher exited unsuccessfully.");
        }
    }
}
