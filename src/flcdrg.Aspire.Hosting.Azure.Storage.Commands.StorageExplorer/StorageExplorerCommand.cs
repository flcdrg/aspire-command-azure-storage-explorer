using System.ComponentModel;
using System.Diagnostics;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;

namespace flcdrg.Aspire.Hosting.Azure.Storage.Commands.StorageExplorer;

internal enum StorageTarget { BlobContainer, Queue, Table }

internal sealed class StorageExplorerCommand(
    AzureStorageResource account,
    StorageTarget? target,
    string? name,
    IDesktopLauncher launcher)
{
    public async Task<ExecuteCommandResult> ExecuteAsync(ExecuteCommandContext context)
    {
        if (account.IsEmulator)
        {
            try
            {
                var blob = new EndpointReference(account, "blob").Port;
                var queue = new EndpointReference(account, "queue").Port;
                var table = new EndpointReference(account, "table").Port;
                var instructions = $"""
                    In Azure Storage Explorer, choose Connect > Local storage emulator and enter these host ports:

                    Blob:  {blob}
                    Queue: {queue}
                    Table: {table}

                    The emulator must be accessible from the machine running Storage Explorer.
                    """;
                return CommandResults.Success("Azurite connection ports are ready.", instructions,
                    CommandResultFormat.Text, displayImmediately: true);
            }
            catch (InvalidOperationException)
            {
                return CommandResults.Failure("The emulator ports are unavailable. Start the storage resource and try again.");
            }
        }

        var resourceName = target == StorageTarget.Table
            ? context.Arguments.TryGetByName("table-name", out var input) ? input.Value : null
            : name;
        if (target is not null && string.IsNullOrWhiteSpace(resourceName))
        {
            return CommandResults.Failure("A storage resource name is required.");
        }

        try
        {
            var id = await account.Id.GetValueAsync(context.CancellationToken).ConfigureAwait(false);
            if (string.IsNullOrEmpty(id))
            {
                return CommandResults.Failure("The Azure storage account resource ID is unavailable.");
            }
            var link = StorageExplorerLinks.Azure(id, target, resourceName);
            launcher.OpenLink(link);
            return CommandResults.Success("Storage Explorer launch requested on the AppHost machine; navigation is not confirmed.");
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
        {
            return CommandResults.Canceled();
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or InvalidOperationException or Win32Exception or IOException or NotSupportedException)
        {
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
}

internal interface IDesktopLauncher
{
    void OpenLink(string link);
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
