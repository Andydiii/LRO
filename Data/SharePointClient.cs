using Newtonsoft.Json;
using System.Net.Http.Headers;
using Newtonsoft.Json.Linq;

public class SharePointClient
{
    private const int ChunkSize = 20971520; // 20MB chunks (increased from 10MB)
    private readonly HttpClient _httpClient;
    private readonly string _folderRelativeUrl;
    private readonly string _serverRelativeUrl;

    public SharePointClient(HttpClient httpClient, string accessToken, string planNumber)
    {
        _httpClient = httpClient;
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        _folderRelativeUrl = $"EMIN INTAKE LIBRARY/MPBSDP/LRO Condo Portal/PoC Test/{planNumber}";
        _serverRelativeUrl = $"/sites/GSIC/EMIN/{_folderRelativeUrl}";
    }

    private async Task<string> GetFormDigestAsync()
    {
        try
        {
            var response = await _httpClient.PostAsync("../contextinfo", new StringContent(""));
            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                throw new Exception($"Error getting form digest: {response.StatusCode} - {errorContent}");
            }
            var content = await response.Content.ReadAsStringAsync();

            var json = JsonConvert.DeserializeObject<JObject>(content);
            if (json == null)
            {
                throw new Exception("Failed to parse contextinfo response");
            }

            var formDigest = json["FormDigestValue"]?.ToString();
            if (string.IsNullOrEmpty(formDigest))
            {
                throw new Exception("Form digest value not found in response");
            }

            return formDigest;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error getting form digest: {ex.Message}");
            throw;
        }
    }

    public async Task UploadFileAsync(IFormFile file)
    {
        // Use chunked upload for files larger than 200MB
        if (file.Length > 200 * 1024 * 1024)
        {
            await UploadFileChunkedAsync(file);
        }
        else
        {
            // Use existing implementation for smaller files
            string uploadUrl = $"GetFolderByServerRelativeUrl('{_folderRelativeUrl}')/Files/add(url='{file.FileName}',overwrite=true)";
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            var fileBytes = ms.ToArray();
            var fileContent = new ByteArrayContent(fileBytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            var response = await _httpClient.PostAsync(uploadUrl, fileContent);
            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                throw new Exception($"Uploading file to Sharepoint failed: {response.StatusCode} - {errorContent}");
            }
        }
    }

    public async Task UploadBytesAsync(string fileName, byte[] fileBytes)
    {
        string uploadUrl = $"GetFolderByServerRelativeUrl('{_folderRelativeUrl}/')/Files/add(url='{fileName}',overwrite=true)";
        var fileContent = new ByteArrayContent(fileBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.wordprocessingml.document");
        var response = await _httpClient.PostAsync(uploadUrl, fileContent);
        if (!response.IsSuccessStatusCode)
        {
            var errorContent = await response.Content.ReadAsStringAsync();
            throw new Exception($"Uploading form data txt file failed: {response.StatusCode} - {errorContent}");
        }
    }

    public async Task CreateFolderAsync()
    {
        var folderBody = new
        {
            // __metadata = new { type = "SP.Folder" },
            ServerRelativeUrl = _serverRelativeUrl
        };
        var content = new StringContent(JsonConvert.SerializeObject(folderBody), System.Text.Encoding.UTF8, "application/json");
        _httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        var response = await _httpClient.PostAsync("folders", content);
        if (!response.IsSuccessStatusCode)
        {
            var errorContent = await response.Content.ReadAsStringAsync();
            throw new Exception($"Creating new SharePoint folder failed: {response.StatusCode} - {errorContent}");
        }
        // If folder already exists, SharePoint will return 500, you may want to handle this gracefully
    }

    private async Task UploadFileChunkedAsync(IFormFile file)
    {
        // Get form digest first
        var formDigest = await GetFormDigestAsync();
        _httpClient.DefaultRequestHeaders.Remove("X-RequestDigest");
        _httpClient.DefaultRequestHeaders.Add("X-RequestDigest", formDigest);
        // Add required headers for SharePoint
        _httpClient.DefaultRequestHeaders.Remove("X-HTTP-Method");
        _httpClient.DefaultRequestHeaders.Add("X-HTTP-Method", "POST");
        _httpClient.DefaultRequestHeaders.Remove("IF-MATCH");
        _httpClient.DefaultRequestHeaders.Add("IF-MATCH", "*");

        //we have to create a blank file first, then later we'll use startupload, continueupload, finishupload to add the content
        var createFileResponse = await _httpClient.PostAsync($"GetFolderByServerRelativeUrl('{_folderRelativeUrl}')/Files/Add(url='{Uri.EscapeDataString(file.FileName)}',overwrite=true)", new StringContent(""));
        if (!createFileResponse.IsSuccessStatusCode)
        {
            var errorContent = await createFileResponse.Content.ReadAsStringAsync();
            throw new Exception($"Creating blank file for chunked upload to Sharepoint failed: {createFileResponse.StatusCode} - {errorContent}");
        }

        // Start upload with empty content
        var uploadId = Guid.NewGuid();
        var startContent = new StringContent("");
        startContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        startContent.Headers.ContentLength = 0;
        var startResponse = await _httpClient.PostAsync($"getfilebyserverrelativeurl('{_serverRelativeUrl}/{file.FileName}')/StartUpload(uploadId=guid'{uploadId}')", startContent);

        if (!startResponse.IsSuccessStatusCode)
        {
            var errorContent = await startResponse.Content.ReadAsStringAsync();
            throw new Exception($"SharePoint start upload failed: {startResponse.StatusCode} - {errorContent}");
        }

        using var stream = file.OpenReadStream();
        var buffer = new byte[ChunkSize];
        long offset = 0;
        int bytesRead;

        while ((bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length)) > 0)
        {
            var chunk = new byte[bytesRead];
            Array.Copy(buffer, chunk, bytesRead);

            // Continue upload
            var continueUploadUrl = $"getfilebyserverrelativeurl('{_serverRelativeUrl}/{file.FileName}')/ContinueUpload(uploadId=guid'{uploadId}',fileOffset={offset})";
            var content = new ByteArrayContent(chunk);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            content.Headers.ContentLength = bytesRead;

            var continueResponse = await _httpClient.PostAsync(continueUploadUrl, content);
            if (!continueResponse.IsSuccessStatusCode)
            {
                var errorContent = await continueResponse.Content.ReadAsStringAsync();
                throw new Exception($"SharePoint chunk upload failed: {continueResponse.StatusCode} - {errorContent}");
            }

            offset += bytesRead;
        }

        // Finish upload
        var finishUploadUrl = $"getfilebyserverrelativeurl('{_serverRelativeUrl}/{file.FileName}')/FinishUpload(uploadId=guid'{uploadId}',fileOffset={offset})";
        var finishContent = new StringContent("");
        finishContent.Headers.ContentLength = 0;
        var finishResponse = await _httpClient.PostAsync(finishUploadUrl, finishContent);

        if (!finishResponse.IsSuccessStatusCode)
        {
            var errorContent = await finishResponse.Content.ReadAsStringAsync();
            throw new Exception($"SharePoint finish upload failed: {finishResponse.StatusCode} - {errorContent}");
        }
    }
}
