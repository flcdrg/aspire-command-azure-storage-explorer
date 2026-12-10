# Aspire Azure Storage Explorer commands

Add an **Open in Storage Explorer** command to Azure storage accounts, blob containers, queues, and the table service:

```csharp
var storage = builder.AddAzureStorage("storage");
storage.WithStorageExplorerCommand();
storage.AddBlobContainer("images").WithStorageExplorerCommand();
storage.AddQueue("jobs").WithStorageExplorerCommand();
storage.AddTables("tables").WithStorageExplorerCommand();
```

Storage Explorer must be installed on the AppHost machine. The table command asks for an existing table's name. Azurite account connections are manual; SAS direct links to individual emulator resources are experimental and may not work. SAS links carry short-lived credentials visible to the local OS and protocol handler. See the [repository documentation](https://github.com/flcdrg/aspire-command-azure-storage-explorer) for prerequisites, sample, and limitations.
