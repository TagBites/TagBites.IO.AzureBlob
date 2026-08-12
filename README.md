# TagBites.IO.AzureBlob

[![Nuget](https://img.shields.io/nuget/v/TagBites.IO.AzureBlob.svg)](https://www.nuget.org/packages/TagBites.IO.AzureBlob/)
![.NET Standard 2.1](https://img.shields.io/badge/.NET%20Standard-2.1-512BD4)
[![License](https://img.shields.io/github/license/TagBites/TagBites.IO.AzureBlob)](https://github.com/TagBites/TagBites.IO.AzureBlob/blob/master/LICENSE.md)
[![Downloads](https://img.shields.io/nuget/dt/TagBites.IO.AzureBlob.svg)](https://www.nuget.org/packages/TagBites.IO.AzureBlob/)

Azure Blob Storage file system support for [TagBites.IO](https://github.com/TagBites/TagBites.IO), built on `Azure.Storage.Blobs`. Browse, read and write an Azure Storage container through the same `FileSystem` API used for local disk and other storages.

## Install

```
dotnet add package TagBites.IO.AzureBlob
```

Targets `netstandard2.1`. Depends on `Azure.Storage.Blobs`.

## Usage

```csharp
using var fs = AzureBlobFileSystem.Create(connectionString, containerName);

var file = fs.GetFile("/reports/summary.txt");
file.WriteAllText("Hello world!");

var content = file.ReadAllText(); // "Hello world!"
```

Connection options, capabilities and limits: [documentation](https://tagbites.com/io/file-systems/azureblob).

## Links

- [Changelog](https://tagbites.com/io/changelog#azureblob)
