using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SendGrid;
using SendGrid.Helpers.Mail;
using DotNetEnv;
using Newtonsoft.Json;
using Microsoft.Extensions.Localization;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Security.Cryptography.X509Certificates;

public class IndexModel : PageModel
{

    private readonly ILogger<IndexModel> _logger;
    private readonly HttpClient _httpClient;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public IndexModel(ILogger<IndexModel> logger, HttpClient httpClient, IStringLocalizer<SharedResource> localizer)
    {
        _logger = logger;
        _httpClient = httpClient;
        _httpClient.BaseAddress = new Uri("https://ontariogov.sharepoint.com/sites/GSIC/EMIN/_api/web/");
        _localizer = localizer;
    }

    [BindProperty] public string CompanyName { get; set; }
    [BindProperty] public string SubmitterName { get; set; }
    [BindProperty] public string SubmitterEmail { get; set; }
    [BindProperty] public string LRO { get; set; }
    [BindProperty] public string PlanNumber { get; set; }
    [BindProperty] public string PINNumber { get; set; }
    [BindProperty] public int StructuralPartNumber { get; set; }
    [BindProperty] public int StructuralPages { get; set; }

    [BindProperty] public int ArchitecturalPartNumber { get; set; }
    [BindProperty] public int ArchitecturalPages { get; set; }

    [BindProperty] public List<IFormFile> UploadedFiles { get; set; }

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync()
    {
        Console.WriteLine("Reached OnPostAsync");
        
        // 1. Get SharePoint access token
        var accessToken = await GetAccessTokenAsync();

        var sharePointClient = new SharePointClient(_httpClient, accessToken, PlanNumber);
        // 2. Create folder for this plan number
        await sharePointClient.CreateFolderAsync();

        // 3. Generate a txt file in memory containing the form data
        var txtFileName = $"Submission_{PlanNumber}_{DateTime.Now:yyyyMMddHHmmss}.txt";
        var txtContent = $@"Submission Details
Company Name: {CompanyName}
Submitter Name: {SubmitterName}
Submitter Email: {SubmitterEmail}
LRO: {LRO}
Plan Number: {PlanNumber}
PIN Number: {PINNumber}
Structural Part Number: {StructuralPartNumber}
Structural Pages: {StructuralPages}
Architectural Part Number: {ArchitecturalPartNumber}
Architectural Pages: {ArchitecturalPages}
";
        byte[] txtBytes = System.Text.Encoding.UTF8.GetBytes(txtContent);

        // 4. Upload the txt file to SharePoint
        await sharePointClient.UploadBytesAsync(txtFileName, txtBytes);

        // 5. Upload all files to the new folder
        if (UploadedFiles != null)
        {
            foreach (var file in UploadedFiles)
            {
                await sharePointClient.UploadFileAsync(file);
            }
        }

        //this one is for the submitters.
        Env.Load();
        var apiKey = Environment.GetEnvironmentVariable("SENDGRID_API_KEY");
        var client = new SendGridClient(apiKey);
        var from_email = new EmailAddress("noreply-plansubmissions@ontario.ca", "Plan Submissions");
        var to_email = new EmailAddress(SubmitterEmail, SubmitterName);
        var subject = _localizer["SubmitterEmailSubject", PlanNumber];
        var plainTextContent = _localizer["SubmitterEmailContent", PlanNumber, "\n\n"];
        var htmlContent = $"<p>{_localizer["SubmitterEmailContent", PlanNumber, "</br></br>"]}</p>";
        var msg = MailHelper.CreateSingleEmail(from_email, to_email, subject, plainTextContent, htmlContent);
        var response = await client.SendEmailAsync(msg).ConfigureAwait(false);
        Console.WriteLine($"SendGrid Response1 Status: {response.StatusCode}");

        //this one is for the LRO staff
        var from_email2 = new EmailAddress("noreply-plansubmissions@ontario.ca", "Plan Submissions");
        var to_email2 = new EmailAddress("Hannah.Ronan@ontario.ca");
        var subject2 = _localizer["ReviewerEmailSubject", PlanNumber];;
        var plainTextContent2 = _localizer["ReviewerEmailContent", PlanNumber, "\n\n"];
        var htmlContent2 = $"<p>{_localizer["ReviewerEmailContent", PlanNumber, "</br></br>"]}</p>";
        var msg2 = MailHelper.CreateSingleEmail(from_email2, to_email2, subject2, plainTextContent2, htmlContent2);
        var response2 = await client.SendEmailAsync(msg2).ConfigureAwait(false);

        Console.WriteLine($"SendGrid Response2 Status: {response.StatusCode}");
        TempData["Success"] = "true";
        return RedirectToPage();
    }

    private async Task<string> GetAccessTokenAsync()
    {
        // Read config
        var config = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json")
            .Build();
        var settings = config.GetRequiredSection("Settings").Get<SharePointSettings>();

        // Create client assertion (JWT)
        string aud = $"https://login.microsoftonline.com/{settings.TenantId}/v2.0/";
        var certificate = new X509Certificate2(settings.CertificatePath, settings.CertificatePassword);
        var claims = new Dictionary<string, object>
        {
            ["aud"] = aud,
            ["sub"] = settings.ClientId,
            ["iss"] = settings.ClientId,
            ["jti"] = Guid.NewGuid().ToString()
        };
        var signingCredentials = new X509SigningCredentials(certificate);
        var securityTokenDescriptor = new SecurityTokenDescriptor
        {
            Claims = claims,
            Expires = DateTime.UtcNow.AddMinutes(10),
            SigningCredentials = signingCredentials
        };
        var tokenHandler = new JsonWebTokenHandler();
        var clientAssertion = tokenHandler.CreateToken(securityTokenDescriptor);

        var url = $"https://login.microsoftonline.com/{settings.TenantId}/oauth2/v2.0/token";
        var body = new Dictionary<string, string>
        {
            { "grant_type", "client_credentials" },
            { "client_id", settings.ClientId },
            { "scope", "https://ontariogov.sharepoint.com/.default" },
            { "client_assertion_type", "urn:ietf:params:oauth:client-assertion-type:jwt-bearer" },
            { "client_assertion", clientAssertion }
        };
        var content = new FormUrlEncodedContent(body);
        var response = await _httpClient.PostAsync(url, content);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync();
        dynamic result = JsonConvert.DeserializeObject(json);
        return result.access_token;
    }
}
