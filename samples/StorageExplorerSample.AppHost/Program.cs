using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);

var storage = builder.AddAzureStorage("storage");
if (!builder.Configuration.GetValue("UseAzureStorage", false))
{
    storage.RunAsEmulator();
}

storage.WithStorageExplorerCommand();
storage.AddBlobContainer("sample-container").WithStorageExplorerCommand();
storage.AddQueue("sample-queue").WithStorageExplorerCommand();
storage.AddTables("tables").WithStorageExplorerCommand();

builder.Build().Run();
