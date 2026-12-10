# Aspire Azure Storage Explorer commands

Add an **Open in Storage Explorer** command to Azure storage accounts, blob containers, queues, and the table service:

```csharp
var storage = builder.AddAzureStorage("storage");
storage.WithStorageExplorerCommand();
storage.AddBlobContainer("images").WithStorageExplorerCommand();
storage.AddQueue("jobs").WithStorageExplorerCommand();
storage.AddTables("tables").WithStorageExplorerCommand();
```

Azure links open Storage Explorer on the AppHost machine; the Azure table command asks for an existing table's name. For Azurite, call `RunAsEmulator()` before registering commands. Commands show the allocated blob, queue, and table ports for manual connection instead of opening a direct link. See the [repository documentation](https://github.com/flcdrg/aspire-command-azure-storage-explorer) for prerequisites, sample, and limitations.
