using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

public class RoleEnforcementApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _client;

    public RoleEnforcementApiTests(WebApplicationFactory<Program> factory)
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"aec-roles-{Guid.NewGuid():N}.db");
        var app = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:DefaultConnection", $"DataSource={dbPath}");
        });
        _client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    [Fact]
    public async Task Register_RejectsSelfSelectedStaffRoles()
    {
        _client.DefaultRequestHeaders.Authorization = null;
        var employee = await _client.PostAsJsonAsync("/api/Auth/register", new
        {
            email = "sneaky.employee@agrienergy.com",
            password = "Employee123!",
            firstName = "Sneaky",
            lastName = "Employee",
            userRole = "Employee"
        });
        Assert.Equal(HttpStatusCode.Forbidden, employee.StatusCode);

        var admin = await _client.PostAsJsonAsync("/api/Auth/register", new
        {
            email = "sneaky.admin@agrienergy.com",
            password = "Admin12345!",
            firstName = "Sneaky",
            lastName = "Admin",
            userRole = "Admin"
        });
        Assert.Equal(HttpStatusCode.Forbidden, admin.StatusCode);
    }

    [Fact]
    public async Task Register_CreatesFarmerOnly()
    {
        _client.DefaultRequestHeaders.Authorization = null;
        var response = await _client.PostAsJsonAsync("/api/Auth/register", new
        {
            email = "thabo.farmer@farm.test",
            password = "Farmer123!",
            firstName = "Thabo",
            lastName = "Mokoena",
            userRole = "Farmer"
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var roles = document.RootElement.GetProperty("user").GetProperty("roles").EnumerateArray().Select(role => role.GetString()).ToArray();
        Assert.Equal(new[] { "Farmer" }, roles);
        Assert.Equal("Farmer", document.RootElement.GetProperty("user").GetProperty("userRole").GetString());
    }

    [Fact]
    public async Task Admin_CanInviteStaff_AndFarmerCannot()
    {
        _client.DefaultRequestHeaders.Authorization = null;
        var adminToken = await LoginAsync("admin@agrienergy.com", "Admin123!");
        using var adminClient = _client;
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var invite = await adminClient.PostAsJsonAsync("/api/Auth/staff", new
        {
            email = "invited.staff@agrienergy.com",
            password = "Staff1234!",
            firstName = "Invited",
            lastName = "Staff",
            role = "Employee"
        });
        Assert.Equal(HttpStatusCode.Created, invite.StatusCode);

        var farmerToken = await LoginAsync("john@farm.com", "Farmer1!");
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", farmerToken);
        var rejected = await adminClient.PostAsJsonAsync("/api/Auth/staff", new
        {
            email = "second.staff@agrienergy.com",
            password = "Staff1234!",
            firstName = "Second",
            lastName = "Staff",
            role = "Admin"
        });
        Assert.Equal(HttpStatusCode.Forbidden, rejected.StatusCode);

        adminClient.DefaultRequestHeaders.Authorization = null;
        var invitedLogin = await adminClient.PostAsJsonAsync("/api/Auth/login", new
        {
            email = "invited.staff@agrienergy.com",
            password = "Staff1234!"
        });
        Assert.Equal(HttpStatusCode.OK, invitedLogin.StatusCode);
        using var invited = JsonDocument.Parse(await invitedLogin.Content.ReadAsStringAsync());
        var roles = invited.RootElement.GetProperty("user").GetProperty("roles").EnumerateArray().Select(role => role.GetString()).ToArray();
        Assert.Contains("Employee", roles);
        Assert.DoesNotContain("Admin", roles);
    }

    [Fact]
    public async Task Farmer_CannotUpdateAnotherFarmersProduct()
    {
        _client.DefaultRequestHeaders.Authorization = null;
        var catalogue = await _client.GetFromJsonAsync<List<ProductRow>>("/api/Products", JsonOptions);
        Assert.NotNull(catalogue);
        var other = catalogue!.First(product => product.FarmerName.Contains("Sarah", StringComparison.OrdinalIgnoreCase));
        var originalName = other.Name;

        var john = await LoginAsync("john@farm.com", "Farmer1!");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", john);
        var update = await _client.PutAsJsonAsync($"/api/Products/{other.Id}", new { name = "Taken over" });
        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);

        _client.DefaultRequestHeaders.Authorization = null;
        var after = await _client.GetFromJsonAsync<ProductRow>($"/api/Products/{other.Id}", JsonOptions);
        Assert.NotNull(after);
        Assert.Equal(originalName, after!.Name);
        Assert.Equal(other.FarmerId, after.FarmerId);
    }

    private async Task<string> LoginAsync(string email, string password)
    {
        var response = await _client.PostAsJsonAsync("/api/Auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("token").GetString() ?? string.Empty;
    }

    private sealed class ProductRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int FarmerId { get; set; }
        public string FarmerName { get; set; } = string.Empty;
    }
}
