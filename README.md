# Aspire Azure Storage Explorer commands

Adds an **Open in Storage Explorer** command to Aspire Azure Storage resources. The command runs on the AppHost machine and asks its desktop to open Microsoft Azure Storage Explorer; this does not launch on a remote dashboard user's computer.

## Install

```shell
dotnet add package flcdrg.Aspire.Hosting.Azure.Storage.Commands.StorageExplorer
```

Requires .NET 10, Aspire 17.0.1 or later in the same Aspire release family, and [Azure Storage Explorer](https://azure.microsoft.com/products/storage/storage-explorer) installed on the AppHost machine. SAS-based direct links require Storage Explorer 1.42 or later and a registered `storageexplorer://` protocol handler.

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

Select **Open in Storage Explorer** in the resource's dashboard actions. The table service command prompts for a table name; it must already exist. CLI callers can supply `--table-name` to the command.

For provisioned Azure Storage, the command uses the storage account's ARM ID and the resource's actual name. Sign in to Storage Explorer with an account that can access the subscription and resource. Only a launch request is confirmed; navigation and permissions are not checked.

For Azurite, the account command launches Storage Explorer and asks you to connect manually. Local emulator connections use the default ports automatically; for Aspire's dynamic ports, choose **Connect** > **Local storage emulator** and enter the host ports displayed on the storage resource in the dashboard. The executable must be discoverable: macOS uses the application name, Windows checks the usual per-user and machine installation directories, and Linux expects the `storage-explorer` command on `PATH`.

The individual container, queue, and table commands **experimentally** generate 15-minute, read-only resource SAS links using the emulator's runtime endpoint. Storage Explorer's support for Azurite SAS direct links, HTTP endpoints and non-default ports has not been established. A launch notification does not mean the link worked. SAS URLs are bearer credentials: the command does not log or display them, but the OS, protocol handler, or local process inspection may expose them. Avoid using this feature on untrusted machines.

## Sample

Start the sample with a local container runtime running:

```shell
aspire run --apphost samples/StorageExplorerSample.AppHost/StorageExplorerSample.AppHost.csproj
```

Azurite is used by default. In the dashboard, try the commands on `storage`, `sample-container`, `sample-queue`, and `tables`. For the table command, first manually connect to the emulator and create a table in Storage Explorer, then enter its name. For each child command, check whether Storage Explorer actually attaches to the intended resource, not just whether the launch notification succeeds.

To try a real Azure account instead, configure Aspire Azure provisioning and set `UseAzureStorage=true` before starting the sample. This can create billable Azure resources. Create a table before testing the table command and sign in to Storage Explorer with appropriate permissions.

## Building and publishing

Run `dotnet test -c Release` and `dotnet pack -c Release`. Packages are written to `artifacts/packages`. The build workflow creates release-draft assets on `main`; the publish workflow pushes release assets to NuGet.org after a release is published. Configure a NuGet.org trusted publisher for this repository and `.github/workflows/publish.yml`, the GitHub `production` environment, and its `NUGET_USER` secret before releasing. No package is published merely by building the project.
