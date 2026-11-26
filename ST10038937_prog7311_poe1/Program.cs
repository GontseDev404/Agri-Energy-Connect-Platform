using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ST10038937_prog7311_poe1.Data;
using ST10038937_prog7311_poe1.Models;
using ST10038937_prog7311_poe1.Services;
using Microsoft.OpenApi.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Microsoft.AspNetCore.Authentication;

var builder = WebApplication.CreateBuilder(args);

// Localization setup
builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    var supportedCultures = new[] { "en-ZA", "af-ZA", "zu-ZA" };
    options.SetDefaultCulture("en-ZA");
    options.AddSupportedCultures(supportedCultures);
    options.AddSupportedUICultures(supportedCultures);
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

// Register MVC and Razor Pages with localization FIRST
builder.Services.AddControllersWithViews()
    .AddViewLocalization(Microsoft.AspNetCore.Mvc.Razor.LanguageViewLocationExpanderFormat.Suffix)
    .AddDataAnnotationsLocalization();
builder.Services.AddRazorPages()
    .AddViewLocalization(Microsoft.AspNetCore.Mvc.Razor.LanguageViewLocationExpanderFormat.Suffix)
    .AddDataAnnotationsLocalization();

// Then register Identity, which also adds the required managers
builder.Services.AddCustomIdentity(); // See Services/IdentityService.cs for configuration

// Observer pattern: Register ProductNotifier as singleton
builder.Services.AddSingleton<ST10038937_prog7311_poe1.Services.ProductNotifier>(serviceProvider => {
    var notifier = new ST10038937_prog7311_poe1.Services.ProductNotifier();
    // Attach a log observer (can add more observers as needed)
    notifier.RegisterObserver(new ST10038937_prog7311_poe1.Services.ProductLogObserver());
    return notifier;
});

// Add JWT Service
builder.Services.AddScoped<IJwtService, JwtService>();

// Add Notification Service
builder.Services.AddScoped<INotificationService, NotificationService>();

// Add Database Optimization Service
builder.Services.AddScoped<IDatabaseOptimizationService, DatabaseOptimizationService>();

// Add Security Service
builder.Services.AddScoped<ISecurityService, SecurityService>();

// Add Database Optimization Service (used by the dashboards)
builder.Services.AddMemoryCache();
builder.Services.AddScoped<IDatabaseOptimizationService, DatabaseOptimizationService>();

// Add HttpContextAccessor for IP logging
builder.Services.AddHttpContextAccessor();

// The signing key is never stored in appsettings. User-secrets and environment
// variables populate JwtSettings:SecretKey. JWT_SECRET is accepted as a fallback.
// Development can start with a local-only key so the prototype runs out of the box.
const string burnedJwtSecret = "your-super-secret-key-with-at-least-32-characters-for-security";
const string developmentJwtFallback = "local-dev-only-agri-energy-connect-jwt-key";
var jwtSettings = builder.Configuration.GetSection("JwtSettings");
var secretKey = jwtSettings["SecretKey"];
if (string.IsNullOrWhiteSpace(secretKey))
{
    secretKey = Environment.GetEnvironmentVariable("JWT_SECRET");
}
if (string.IsNullOrWhiteSpace(secretKey) || secretKey == burnedJwtSecret)
{
    if (builder.Environment.IsDevelopment())
    {
        secretKey = developmentJwtFallback;
        Console.WriteLine("WARNING: Using the development-only JWT signing key. Set JwtSettings:SecretKey with user-secrets, JwtSettings__SecretKey, or JWT_SECRET before any non-local use. The key previously committed in appsettings.json is burned.");
    }
    else
    {
        throw new InvalidOperationException("JWT signing key is not configured. Set JwtSettings__SecretKey or JWT_SECRET.");
    }
}
if (Encoding.UTF8.GetByteCount(secretKey) < 32)
{
    throw new InvalidOperationException("JWT signing key must be at least 32 bytes.");
}

// Keep token generation and validation on the same key, including the development fallback.
builder.Configuration["JwtSettings:SecretKey"] = secretKey;

var issuer = jwtSettings["Issuer"] ?? "AgriEnergyConnect";
var audience = jwtSettings["Audience"] ?? "AgriEnergyConnectUsers";

const string smartAuthScheme = "Smart";
builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = smartAuthScheme;
    options.DefaultAuthenticateScheme = smartAuthScheme;
    options.DefaultChallengeScheme = smartAuthScheme;
})
.AddPolicyScheme(smartAuthScheme, "Cookie or JWT", options =>
{
    options.ForwardDefaultSelector = context =>
    {
        var authorization = context.Request.Headers.Authorization.ToString();
        if (!string.IsNullOrEmpty(authorization) && authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return JwtBearerDefaults.AuthenticationScheme;
        }

        return IdentityConstants.ApplicationScheme;
    };
})
.AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey)),
        ValidateIssuer = true,
        ValidIssuer = issuer,
        ValidateAudience = true,
        ValidAudience = audience,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero
    };
});

// Add Swagger/OpenAPI support
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Agri-Energy Connect Platform API",
        Version = "v1",
        Description = "RESTful API for the Agri-Energy Connect Platform."
    });
    
    // Add JWT authentication to Swagger
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT Authorization header using the Bearer scheme. Example: \"Authorization: Bearer {token}\"",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            new string[] {}
        }
    });
    
    // Enable XML comments if available
    var xmlFile = $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = System.IO.Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (System.IO.File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath);
    }
});


builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Identity/Account/Login";
    options.LogoutPath = "/Identity/Account/Logout";
    options.AccessDeniedPath = "/Identity/Account/AccessDenied";
    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
});

var app = builder.Build();

// Add global exception logging middleware
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (Exception ex)
    {
        var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An unhandled exception occurred while processing the request.");
        if (context.Response.HasStarted)
        {
            throw;
        }

        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsJsonAsync(new { message = "An unexpected error occurred." });
            return;
        }

        context.Response.Redirect("/Home/Error");
    }
});

// Use localization
var locOptions = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<RequestLocalizationOptions>>();
app.UseRequestLocalization(locOptions.Value);

// Enable Swagger middleware
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "Agri-Energy Connect Platform API v1");
    options.RoutePrefix = "swagger";
});

// Initialize the database with seed data
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        // Get database context and managers
        var context = services.GetRequiredService<ApplicationDbContext>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        
        // Ensure database is created
        context.Database.EnsureCreated();
        
        // Initialize with seed data
        await DbInitializer.Initialize(services, userManager, roleManager);
        
        Console.WriteLine("Database initialized successfully.");
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while seeding the database.");
        throw;
    }
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
}
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRazorPages();

app.Run();

public partial class Program { }
