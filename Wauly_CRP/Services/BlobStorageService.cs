using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Wauly_CRP.Services;

public class BlobStorageService
{
    private readonly BlobContainerClient _containerClient;

    public BlobStorageService(IConfiguration configuration)
    {
        var connectionString =
            configuration["AzureBlobStorage:ConnectionString"];

        var containerName =
            configuration["AzureBlobStorage:ContainerName"];

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Azure Blob Storage connection string is not configured.");
        }

        if (string.IsNullOrWhiteSpace(containerName))
        {
            throw new InvalidOperationException(
                "Azure Blob Storage container name is not configured.");
        }

        var blobServiceClient =
            new BlobServiceClient(connectionString);

        _containerClient =
            blobServiceClient.GetBlobContainerClient(containerName);
    }

    public async Task<string> UploadAsync(
    string blobName,
    Stream fileStream,
    string contentType)
    {
        await _containerClient.CreateIfNotExistsAsync(
            PublicAccessType.None);

        var blobClient = _containerClient.GetBlobClient(blobName);

        var uploadOptions = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders
            {
                ContentType = contentType
            }
        };

        await blobClient.UploadAsync(fileStream, uploadOptions);

        // Return the complete Blob Storage URL
        return blobClient.Uri.ToString();
    }

    public async Task<Stream?> DownloadAsync(string blobPath)
    {
        if (string.IsNullOrWhiteSpace(blobPath))
            return null;

        string blobName;

        // If database contains full Blob URL, extract the Blob name
        if (Uri.TryCreate(blobPath, UriKind.Absolute, out var uri))
        {
            var path = Uri.UnescapeDataString(uri.AbsolutePath);

            var containerPrefix = $"/{_containerClient.Name}/";

            if (!path.StartsWith(
                    containerPrefix,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "The Blob URL does not belong to the configured container.");
            }

            blobName = path[containerPrefix.Length..];
        }
        else
        {
            // Database contains only the Blob name
            blobName = blobPath;
        }

        var blobClient = _containerClient.GetBlobClient(blobName);

        if (!await blobClient.ExistsAsync())
            return null;

        return await blobClient.OpenReadAsync();
    }

    public async Task DeleteAsync(string blobName)
    {
        var blobClient =
            _containerClient.GetBlobClient(blobName);

        await blobClient.DeleteIfExistsAsync();
    }

    public async Task<bool> ExistsAsync(string blobName)
    {
        var blobClient =
            _containerClient.GetBlobClient(blobName);

        return await blobClient.ExistsAsync();
    }
}