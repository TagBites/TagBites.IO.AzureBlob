using System.Net;
using System.Net.Sockets;
using System.Text;

namespace TagBites.IO.AzureBlob.Tests;

internal sealed class FakeBlobServer : IDisposable
{
    private const string AccountName = "devstoreaccount1";
    private const string ContainerName = "documents";
    private const string Timestamp = "Tue, 22 Dec 2026 10:00:00 GMT";

    private readonly HttpListener _listener = new();
    private readonly string _address;
    private readonly Dictionary<string, (string Content, string? CopyStatus, string? CopyId)> _blobs = [];

    public string CopyStatus { get; set; } = "success";
    public bool ReplacesFinishedCopies { get; set; }
    public IEnumerable<string> Names => _blobs.Keys.Order(StringComparer.Ordinal);

    public FakeBlobServer()
    {
        _address = $"http://127.0.0.1:{GetFreePort()}/";
        _listener.Prefixes.Add(_address);
        _listener.Start();
        _ = ServeAsync();
    }


    public void Add(string name, string content) => _blobs[name] = (content, null, null);
    public string GetContent(string name) => _blobs[name].Content;
    public FileSystem CreateFileSystem()
    {
        var key = Convert.ToBase64String(Encoding.UTF8.GetBytes("key of the fake server"));
        return AzureBlobFileSystem.Create($"DefaultEndpointsProtocol=http;AccountName={AccountName};AccountKey={key};BlobEndpoint={_address}{AccountName};", ContainerName);
    }

    public void Dispose() => _listener.Close();

    private async Task ServeAsync()
    {
        while (true)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            Handle(context.Request, context.Response);
            context.Response.Close();
        }
    }
    private void Handle(HttpListenerRequest request, HttpListenerResponse response)
    {
        var name = GetName(request.Url!);
        response.Headers["Last-Modified"] = Timestamp;
        response.Headers["ETag"] = "\"0x1\"";

        switch (request.HttpMethod)
        {
            case "GET" when request.QueryString["comp"] == "list":
                var content = Encoding.UTF8.GetBytes(GetListing(request.QueryString["prefix"] ?? string.Empty));
                response.ContentType = "application/xml";
                response.OutputStream.Write(content);
                break;

            case "PUT" when request.Headers["x-ms-copy-source"] is { } source:
                _blobs[name] = (CopyStatus == "success" ? _blobs[GetName(new Uri(source))].Content : string.Empty, CopyStatus, name);
                response.StatusCode = (int)HttpStatusCode.Accepted;
                response.Headers["x-ms-copy-id"] = name;
                response.Headers["x-ms-copy-status"] = "pending";
                break;

            case "HEAD" when _blobs.TryGetValue(name, out var blob):
                response.ContentLength64 = blob.Content.Length;
                if (blob.CopyStatus != null)
                {
                    response.Headers["x-ms-copy-id"] = blob.CopyId;
                    response.Headers["x-ms-copy-status"] = blob.CopyStatus;
                    if (ReplacesFinishedCopies)
                        _blobs[name] = ("replacement", "success", "another copy");
                }
                break;

            case "DELETE" when _blobs.Remove(name):
                response.StatusCode = (int)HttpStatusCode.Accepted;
                break;

            default:
                response.StatusCode = (int)HttpStatusCode.NotFound;
                response.Headers["x-ms-error-code"] = "BlobNotFound";
                break;
        }
    }
    private string GetListing(string prefix)
    {
        var blobs = Names
            .Where(x => x.StartsWith(prefix, StringComparison.Ordinal))
            .Select(x => $"<Blob><Name>{x}</Name><Properties><Last-Modified>{Timestamp}</Last-Modified><Content-Length>{_blobs[x].Content.Length}</Content-Length></Properties></Blob>");
        return $"<?xml version=\"1.0\" encoding=\"utf-8\"?><EnumerationResults><Blobs>{string.Concat(blobs)}</Blobs><NextMarker /></EnumerationResults>";
    }

    private static string GetName(Uri url)
    {
        var path = Uri.UnescapeDataString(url.AbsolutePath);
        var prefix = $"/{AccountName}/{ContainerName}/";
        return path.StartsWith(prefix, StringComparison.Ordinal) ? path[prefix.Length..] : string.Empty;
    }
    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
