# Aspire Azure Storage Explorer commands

Adds an **Open in Storage Explorer** command to Aspire Azure Storage resources. The command runs on the AppHost machine and asks its desktop to open Microsoft Azure Storage Explorer; this does not launch on a remote dashboard user's computer.

## Install

```shell
dotnet add package flcdrg.Aspire.Hosting.Azure.Storage.Commands.StorageExplorer
```

Requires .NET 10, Aspire 17.0.1 or later in the same Aspire release family, and [Azure Storage Explorer](https://azure.microsoft.com/products/storage/storage-explorer). Azure direct links require a registered `storageexplorer://` protocol handler on the AppHost machine.

## Usage

```csharp
var storage = builder.AddAzureStorage("storage");
// For local development:
storage.RunAsEmulator();

storage.WithStorageExplorerCommand();
storage.AddBlobContainer("images").WithStorageExplorerCommand();
storage.AddQueue("jobs").WithStorageExplorerCommand();
storage.AddTables("tables").WithStorageExplorerCommand();
```

Select **Open in Storage Explorer** in the resource's dashboard actions. For Azure, the table service command prompts for a table name; it must already exist. CLI callers can supply `--table-name` to the command.

For provisioned Azure Storage, the command uses the storage account's ARM ID and the resource's actual name. Sign in to Storage Explorer with an account that can access the subscription and resource. Only a launch request is confirmed; navigation and permissions are not checked.

For Azurite, configure `RunAsEmulator()` before registering the commands. Any of the commands shows a dialog with the allocated blob, queue, and table host ports; CLI callers receive the same information as command output. In Storage Explorer, choose **Connect** > **Local storage emulator** and enter those ports. The emulator must be accessible from the machine running Storage Explorer; the command does not launch it or navigate to a child resource.

## Sample

Start the sample with a local container runtime running:

```shell
aspire run --apphost samples/StorageExplorerSample.AppHost/StorageExplorerSample.AppHost.csproj
```

Azurite is used by default. In the dashboard, try the commands on `storage`, `sample-container`, `sample-queue`, and `tables`; each shows the same emulator connection ports.

To try a real Azure account instead, configure Aspire Azure provisioning and set `UseAzureStorage=true` before starting the sample. This can create billable Azure resources. Create a table before testing the table command and sign in to Storage Explorer with appropriate permissions.

## Building and publishing

Run `dotnet test -c Release` and `dotnet pack -c Release`. Packages are written to `artifacts/packages`. The build workflow creates release-draft assets on `main`; the publish workflow pushes release assets to NuGet.org after a release is published. Configure a NuGet.org trusted publisher for this repository and `.github/workflows/publish.yml`, the GitHub `production` environment, and its `NUGET_USER` secret before releasing. No package is published merely by building the project.
