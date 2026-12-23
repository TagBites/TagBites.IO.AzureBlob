using Azure.Storage.Blobs;

namespace TagBites.IO.AzureBlob;

/// <summary>
/// Exposes static methods for creating an Azure Blob Storage file system.
/// </summary>
public static class AzureBlobFileSystem
{
    /// <summary>
    /// Creates an Azure Blob Storage file system.
    /// </summary>
    /// <param name="connectionString">The Azure Storage account connection string.</param>
    /// <param name="containerName">The name of an existing blob container.</param>
    /// <returns>An Azure Blob Storage file system contains the procedures that are used to perform file and directory operations.</returns>
    public static FileSystem Create(string connectionString, string containerName) =>
        new(new AzureBlobFileSystemOperations(connectionString, containerName));
    /// <summary>
    /// Creates an Azure Blob Storage file system using a caller-supplied client, e.g. one that authenticates with a managed identity.
    /// </summary>
    /// <remarks>
    /// A shared access signature belongs in the address of the client. <c>Move</c> passes the address of the source to the service,
    /// and a signature passed as <c>AzureSasCredential</c> is not a part of it.
    /// </remarks>
    /// <param name="client">The client of an existing blob container.</param>
    /// <returns>An Azure Blob Storage file system contains the procedures that are used to perform file and directory operations.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
    public static FileSystem Create(BlobContainerClient client) => new(new AzureBlobFileSystemOperations(client));
}
