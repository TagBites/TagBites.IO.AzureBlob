using System.Net;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using TagBites.IO.AzureBlob.Utils;
using TagBites.IO.Operations;

namespace TagBites.IO.AzureBlob;

internal class AzureBlobFileSystemOperations : IFileSystemAsyncWriteOperations, IFileSystemFeatureSupport
{
    private const string DirectoryMarkerName = ".tagbites-directory";
    private const char DirectorySeparator = '/';
    private const string DirectorySeparatorString = "/";

    private readonly BlobContainerClient _containerClient;

    public string Kind => "azureblob";
    public string Name => _containerClient.Name;

    FileSystemOperationsFeatures IFileSystemFeatureSupport.Features => FileSystemOperationsFeatures.ConcurrentWriteOperations | FileSystemOperationsFeatures.RootedPaths;

    public AzureBlobFileSystemOperations(string connectionString, string containerName)
    {
        if (containerName == null)
            throw new ArgumentNullException(nameof(containerName));

        _containerClient = new BlobContainerClient(connectionString, containerName);
    }
    public AzureBlobFileSystemOperations(BlobContainerClient client) => _containerClient = client ?? throw new ArgumentNullException(nameof(client));


    public async Task<IFileSystemStructureLinkInfo?> GetLinkInfoAsync(string fullName)
    {
        if (PathUtils.ToBlobName(fullName, DirectorySeparator).Length == 0)
            return new DirectoryInfo(fullName);

        try
        {
            return await GetLinkInfoCoreAsync(fullName);
        }
        catch (RequestFailedException e) when (e.Status == (int)HttpStatusCode.NotFound)
        {
            return await GetMarkerInfoAsync(fullName)
                ?? await GetUnmarkedDirectoryInfoAsync(fullName);
        }
    }
    private async Task<IFileSystemStructureLinkInfo> GetLinkInfoCoreAsync(string fullName)
    {
        var blobName = PathUtils.ToBlobName(fullName, DirectorySeparator);
        var blobClient = _containerClient.GetBlobClient(blobName);
        var response = await blobClient.GetPropertiesAsync();
        return new FileInfo(fullName, response.Value);
    }
    private async Task<DirectoryInfo?> GetMarkerInfoAsync(string fullName)
    {
        var markerName = PathUtils.GetCorrectDirectoryFullName(fullName, DirectorySeparator) + DirectoryMarkerName;
        try
        {
            var response = await _containerClient.GetBlobClient(markerName).GetPropertiesAsync();
            return new DirectoryInfo(fullName, response.Value);
        }
        catch (RequestFailedException e) when (e.Status == (int)HttpStatusCode.NotFound)
        {
            return null;
        }
    }
    private async Task<DirectoryInfo?> GetUnmarkedDirectoryInfoAsync(string fullName)
    {
        var directoryFullName = PathUtils.GetCorrectDirectoryFullName(fullName, DirectorySeparator);
        try
        {
            // Intermediate ancestors never get their own marker blob, only the leaf does - treat the directory as existing if anything shares its prefix.
            await foreach (var _ in _containerClient.GetBlobsAsync(BlobTraits.None, BlobStates.None, prefix: directoryFullName, cancellationToken: default))
                return new DirectoryInfo(fullName);
        }
        catch (RequestFailedException e) when (e.Status == (int)HttpStatusCode.Forbidden) { /* ignored */ }

        return null;
    }

    public async Task ReadFileAsync(FileLink file, Stream stream)
    {
        var blobName = PathUtils.ToBlobName(file.FullName, DirectorySeparator);
        var blobClient = _containerClient.GetBlobClient(blobName);
        await blobClient.DownloadToAsync(stream);
    }
    public async Task<IFileLinkInfo> WriteFileAsync(FileLink file, Stream stream, bool overwrite)
    {
        var blobName = PathUtils.ToBlobName(file.FullName, DirectorySeparator);
        var blobClient = _containerClient.GetBlobClient(blobName);

        try
        {
            await blobClient.UploadAsync(stream, overwrite);
        }
        catch (RequestFailedException e) when (!overwrite && e.Status == (int)HttpStatusCode.Conflict)
        {
            throw new IOException($"Unable to create a new file. File already exists: {file.FullName}", e);
        }

        var response = await blobClient.GetPropertiesAsync();
        return new FileInfo(file.FullName, response.Value);
    }
    public async Task<IFileLinkInfo> MoveFileAsync(FileLink source, FileLink destination, bool overwrite)
    {
        var sourceBlobName = PathUtils.ToBlobName(source.FullName, DirectorySeparator);
        var sourceClient = _containerClient.GetBlobClient(sourceBlobName);
        var destinationBlobName = PathUtils.ToBlobName(destination.FullName, DirectorySeparator);
        var destinationClient = _containerClient.GetBlobClient(destinationBlobName);

        if (!overwrite && await destinationClient.ExistsAsync())
            throw new IOException($"Unable to move a new file. File already exists: {destination.FullName}");

        var properties = await CopyBlobAsync(sourceClient, destinationClient);
        await sourceClient.DeleteIfExistsAsync();

        return new FileInfo(destination.FullName, properties);
    }
    private static async Task<BlobProperties> CopyBlobAsync(BlobClient source, BlobClient destination)
    {
        var operation = await destination.StartCopyFromUriAsync(source.Uri);
        await operation.WaitForCompletionAsync();

        var properties = (await destination.GetPropertiesAsync()).Value;
        if (properties.CopyId != operation.Id)
            throw new IOException($"Unable to copy '{source.Name}' to '{destination.Name}'. The destination was overwritten in the meantime.");
        if (properties.CopyStatus != CopyStatus.Success)
            throw new IOException($"Unable to copy '{source.Name}' to '{destination.Name}'. Copy status: {properties.CopyStatus}. {properties.CopyStatusDescription}".TrimEnd());

        return properties;
    }
    public async Task DeleteFileAsync(FileLink file)
    {
        var blobName = PathUtils.ToBlobName(file.FullName, DirectorySeparator);
        await _containerClient.GetBlobClient(blobName).DeleteIfExistsAsync();
    }

    public async Task<IFileSystemStructureLinkInfo> CreateDirectoryAsync(DirectoryLink directory)
    {
        var directoryFullName = PathUtils.GetCorrectDirectoryFullName(directory.FullName, DirectorySeparator);
        var blobClient = _containerClient.GetBlobClient(directoryFullName + DirectoryMarkerName);

        using (var emptyStream = new MemoryStream([]))
            await blobClient.UploadAsync(emptyStream, overwrite: true);

        var response = await blobClient.GetPropertiesAsync();
        return new DirectoryInfo(directory.FullName, response.Value);
    }
    public async Task<IFileSystemStructureLinkInfo> MoveDirectoryAsync(DirectoryLink source, DirectoryLink destination)
    {
        var sourceFullName = PathUtils.GetCorrectDirectoryFullName(source.FullName, DirectorySeparator);
        var destinationFullName = PathUtils.GetCorrectDirectoryFullName(destination.FullName, DirectorySeparator);

        await foreach (var blobItem in _containerClient.GetBlobsAsync(BlobTraits.None, BlobStates.None, sourceFullName, CancellationToken.None))
        {
            var destinationKey = destinationFullName + blobItem.Name[sourceFullName.Length..];
            var sourceClient = _containerClient.GetBlobClient(blobItem.Name);
            var destinationClient = _containerClient.GetBlobClient(destinationKey);

            await CopyBlobAsync(sourceClient, destinationClient);
            await sourceClient.DeleteIfExistsAsync();
        }

        return await GetLinkInfoAsync(destination.FullName)
            ?? throw new IOException($"Failed to move directory: {source.FullName}");
    }
    public async Task DeleteDirectoryAsync(DirectoryLink directory, bool recursive)
    {
        var directoryFullName = PathUtils.GetCorrectDirectoryFullName(directory.FullName, DirectorySeparator);
        var markerName = directoryFullName + DirectoryMarkerName;

        if (recursive)
        {
            await foreach (var blobItem in _containerClient.GetBlobsAsync(BlobTraits.None, BlobStates.None, directoryFullName, CancellationToken.None))
                await _containerClient.GetBlobClient(blobItem.Name).DeleteIfExistsAsync();
        }
        else
        {
            var hasOtherContent = false;
            await foreach (var blobItem in _containerClient.GetBlobsAsync(BlobTraits.None, BlobStates.None, directoryFullName, CancellationToken.None))
            {
                if (blobItem.Name != markerName)
                {
                    hasOtherContent = true;
                    break;
                }
            }

            if (hasOtherContent)
                throw new IOException($"Folder is not empty: {directory.FullName}");

            await _containerClient.GetBlobClient(markerName).DeleteIfExistsAsync();
        }
    }

    public async Task<IList<IFileSystemStructureLinkInfo>> GetLinksAsync(DirectoryLink directory, FileSystem.ListingOptions options)
    {
        var directoryFullName = PathUtils.GetCorrectDirectoryFullName(directory.FullName, DirectorySeparator);
        options.RecursiveHandled = true;

        var result = new List<IFileSystemStructureLinkInfo>();

        if (options.Recursive)
        {
            var directories = new Dictionary<string, DirectoryInfo>();

            await foreach (var blobItem in _containerClient.GetBlobsAsync(BlobTraits.None, BlobStates.None, directoryFullName, CancellationToken.None))
            {
                if (blobItem.Name == directoryFullName + DirectoryMarkerName)
                    continue; // this directory's own marker, not a child

                for (var index = directoryFullName.Length; (index = blobItem.Name.IndexOf(DirectorySeparator, index)) >= 0; index++)
                {
                    var directoryName = blobItem.Name[..(index + 1)];
                    if (!directories.ContainsKey(directoryName))
                        directories.Add(directoryName, new DirectoryInfo(GetFullName(directoryName)));
                }

                if (blobItem.Name.EndsWith(DirectoryMarkerName, StringComparison.Ordinal))
                {
                    var directoryName = blobItem.Name[..^DirectoryMarkerName.Length];
                    directories[directoryName] = new DirectoryInfo(GetFullName(directoryName), blobItem);
                }
                else if (options.SearchForFiles)
                    result.Add(new FileInfo(GetFullName(blobItem.Name), blobItem));
            }

            if (options.SearchForDirectories)
                result.AddRange(directories.Values);
        }
        else
        {
            await foreach (var item in _containerClient.GetBlobsByHierarchyAsync(BlobTraits.None, BlobStates.None, DirectorySeparatorString, directoryFullName, default))
            {
                if (item.IsPrefix)
                {
                    if (options.SearchForDirectories)
                    {
                        var fullName = GetFullName(item.Prefix);
                        result.Add(await GetMarkerInfoAsync(fullName) ?? new DirectoryInfo(fullName));
                    }
                }
                else if (item.IsBlob && item.Blob.Name != directoryFullName + DirectoryMarkerName)
                {
                    if (options.SearchForFiles)
                        result.Add(new FileInfo(GetFullName(item.Blob.Name), item.Blob));
                }
            }
        }

        return result;

        string GetFullName(string blobName) => PathUtils.CombineFullName(directory.FullName, blobName[directoryFullName.Length..], DirectorySeparator);
    }

    public async Task<IFileSystemStructureLinkInfo> UpdateMetadataAsync(FileSystemStructureLink link, IFileSystemLinkMetadata metadata)
    {
        return (await GetLinkInfoAsync(link.FullName))!;
    }

    private class FileInfo : IFileLinkInfo
    {
        public string FullName { get; }
        public bool Exists => true;
        public bool? IsDirectory => false;
        public DateTime? CreationTime { get; }
        public DateTime? LastWriteTime { get; }
        public bool IsHidden => false;
        public bool IsReadOnly => false;

        public string ContentPath => FullName;
        public FileHash Hash { get; }
        public long Length { get; }

        public FileInfo(string fullName, BlobProperties properties)
        {
            FullName = fullName;
            CreationTime = properties.LastModified.LocalDateTime;
            LastWriteTime = properties.LastModified.LocalDateTime;
            Length = properties.ContentLength;
            Hash = properties.ContentHash is { Length: > 0 }
                ? new FileHash(FileHashAlgorithm.Md5, BitConverter.ToString(properties.ContentHash))
                : FileHash.Empty;
        }
        public FileInfo(string fullName, BlobItem item)
        {
            FullName = fullName;
            CreationTime = item.Properties.LastModified?.LocalDateTime;
            LastWriteTime = item.Properties.LastModified?.LocalDateTime;
            Length = item.Properties.ContentLength ?? 0;
            Hash = item.Properties.ContentHash is { Length: > 0 }
                ? new FileHash(FileHashAlgorithm.Md5, BitConverter.ToString(item.Properties.ContentHash))
                : FileHash.Empty;
        }
    }
    private class DirectoryInfo : IFileSystemStructureLinkInfo
    {
        public string FullName { get; }
        public bool Exists => true;
        public bool? IsDirectory => true;
        public DateTime? CreationTime { get; }
        public DateTime? LastWriteTime { get; }
        public bool IsHidden => false;
        public bool IsReadOnly => false;

        public DirectoryInfo(string fullName, BlobProperties properties)
        {
            FullName = fullName;
            CreationTime = properties.LastModified.LocalDateTime;
            LastWriteTime = properties.LastModified.LocalDateTime;
        }
        public DirectoryInfo(string fullName, BlobItem item)
        {
            FullName = fullName;
            CreationTime = item.Properties.LastModified?.LocalDateTime;
            LastWriteTime = item.Properties.LastModified?.LocalDateTime;
        }
        public DirectoryInfo(string fullName)
        {
            FullName = fullName;
        }
    }
}
