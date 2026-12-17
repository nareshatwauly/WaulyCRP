using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Npgsql;
using Wauly_CRP.Models.Telemetry;
using Wauly_CRP.Services.Telemetry;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using Wauly_CRP.Components;
using Wauly_CRP.Data;
using Wauly_CRP.Models;
using Wauly_CRP.Services;
using AppAuthenticationService = Wauly_CRP.Services.AuthenticationService;
using Dapper;
using Microsoft.AspNetCore.Http;

var builder = WebApplication.CreateBuilder(args);

// PostgreSQL configuration
var connectionString = builder.Configuration
    .GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "Database connection string is missing.");

builder.Services.AddSingleton(
    Npgsql.NpgsqlDataSource.Create(connectionString));

builder.Services.AddScoped<DbConnectionFactory>();

// Application services
builder.Services.AddScoped<PlatformService>();
builder.Services.AddScoped<ReleaseBuildService>();
builder.Services.AddScoped<AppAuthenticationService>();
builder.Services.AddScoped<FieldReportService>();
builder.Services.AddScoped<BuildDownloadService>();
builder.Services.AddScoped<ApprovalBuildService>();
builder.Services.AddScoped<HardwareDetailService>();

// Telemetry services
builder.Services.AddSingleton<TelemetryDbConnectionFactory>();
builder.Services.AddScoped<CrashTelemetryService>();
builder.Services.AddScoped<PlatformOverviewService>();

// Password hashing
builder.Services.AddSingleton<PasswordHasher<ApplicationUser>>();

// Azure Blob Storage
builder.Services.AddSingleton<BlobStorageService>();

// [JWT ADDED] Read JWT settings from configuration
var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtIssuer = jwtSection["Issuer"]
    ?? throw new InvalidOperationException("Jwt:Issuer is missing.");
var jwtAudience = jwtSection["Audience"]
    ?? throw new InvalidOperationException("Jwt:Audience is missing.");
var jwtKey = jwtSection["Key"]
    ?? throw new InvalidOperationException("Jwt:Key is missing.");
var jwtExpiryMinutes = int.TryParse(jwtSection["ExpiryMinutes"], out var mins)
    ? mins
    : 60;

var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));

// [UPDATED] Keep Cookie as default for existing app, and add JwtBearer scheme
builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    })
    .AddCookie(options =>
    {
        options.Cookie.Name = "Wauly.CRP.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;

        options.LoginPath = "/login";
        options.AccessDeniedPath = "/access-denied";

        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    })
    .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,

            ValidateAudience = true,
            ValidAudience = jwtAudience,

            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,

            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

// [UPDATED] Existing policies + TelemetryJwt policy using Bearer scheme
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("TelemetryJwt", policy =>
    {
        policy.AuthenticationSchemes.Add(JwtBearerDefaults.AuthenticationScheme);
        policy.RequireAuthenticatedUser();
    });

    options.AddPolicy("TechTeamOnly", policy =>
        policy.RequireRole("Team Admin", "Team Member")
              .RequireClaim("Team", "TechTeam"));

    options.AddPolicy("OperationTeamOnly", policy =>
        policy.RequireRole("Team Admin", "Team Member")
              .RequireClaim("Team", "OperationTeam"));

    // Both teams can view complaints and responses
    options.AddPolicy("FieldReportView", policy =>
        policy.RequireRole("Team Admin", "Team Member")
              .RequireAssertion(context =>
                  context.User.HasClaim("Team", "TechTeam") ||
                  context.User.HasClaim("Team", "OperationTeam")));

    // Both operational team and TechTeam can respond
    options.AddPolicy("FieldReportRespond", policy =>
         policy.RequireAssertion(context =>
         {
             var team = context.User.FindFirst("Team")?.Value;

             bool validTeam =
                 team == "TechTeam" ||
                 team == "OperationTeam";

             bool validRole =
                 context.User.IsInRole("Team Admin") ||
                 context.User.IsInRole("Team Member");

             return validTeam && validRole;
         }));
});

builder.Services.AddCascadingAuthenticationState();

// Blazor configuration
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options =>
    {
        options.DetailedErrors = builder.Environment.IsDevelopment();
    });

builder.Services.Configure<EmailSettings>(
    builder.Configuration.GetSection("EmailSettings"));

builder.Services.AddScoped<InvitationEmailService>();

builder.Services.AddScoped<InvitationTokenService>();

var app = builder.Build();

// HTTP pipeline
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseAuthentication();

app.UseAuthorization();

app.UseAntiforgery();

// Login endpoint
app.MapPost(
    "/account/login",
    async (
        HttpContext context,
        AppAuthenticationService authenticationService,
        IAntiforgery antiforgery) =>
    {
        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch (AntiforgeryValidationException)
        {
            return Results.Redirect("/login?error=invalid");
        }

        var form = await context.Request.ReadFormAsync();

        var email = form["Email"].ToString();
        var password = form["Password"].ToString();

        if (string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(password))
        {
            return Results.Redirect("/login?error=invalid");
        }

        var user = await authenticationService.ValidateUserAsync(
            email,
            password);

        if (user == null)
        {
            return Results.Redirect("/login?error=invalid");
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.RoleName ?? string.Empty),
            new("Team", user.Team)
        };

        var identity = new ClaimsIdentity(
            claims,
            CookieAuthenticationDefaults.AuthenticationScheme);

        var principal = new ClaimsPrincipal(identity);

        await context.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties
            {
                IsPersistent = true,
                AllowRefresh = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8)
            });

        return Results.Redirect("/");
    })
    .AllowAnonymous();

// [JWT ADDED] Token endpoint for API / device clients calling /api/telemetry/*
app.MapPost(
    "/api/telemetry/token",
    async Task<IResult> (
        TelemetryTokenRequest request,
        AppAuthenticationService authenticationService) =>
    {
        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password))
        {
            return Results.BadRequest(new
            {
                message = "Email and password are required."
            });
        }

        var user = await authenticationService.ValidateUserAsync(
            request.Email,
            request.Password);

        if (user is null)
        {
            return Results.Unauthorized();
        }

        var now = DateTime.UtcNow;
        var expiresAt = now.AddMinutes(jwtExpiryMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.Name, user.FullName),
            new("Team", user.Team),
            new("scope", "telemetry.write")
        };

        if (!string.IsNullOrWhiteSpace(user.RoleName))
        {
            claims.Add(new Claim(ClaimTypes.Role, user.RoleName));
        }

        var credentials = new SigningCredentials(
            signingKey,
            SecurityAlgorithms.HmacSha256);

        var tokenDescriptor = new JwtSecurityToken(
            issuer: jwtIssuer,
            audience: jwtAudience,
            claims: claims,
            notBefore: now,
            expires: expiresAt,
            signingCredentials: credentials);

        var accessToken = new JwtSecurityTokenHandler()
            .WriteToken(tokenDescriptor);

        return Results.Ok(new
        {
            accessToken,
            tokenType = "Bearer",
            expiresIn = jwtExpiryMinutes * 60
        });
    })
    .WithName("IssueTelemetryToken")
    .WithTags("Telemetry")
    .AllowAnonymous();

// Get latest release ID by Version and Platform (ordered by uploaded_at DESC), protected by JWT
app.MapPost(
    "/api/crp/get-release-id",
    async Task<IResult> (
        GetReleaseIdRequest? request,
        ReleaseBuildService service,
        CancellationToken cancellationToken) =>
    {
        if (request is null)
        {
            return Results.BadRequest(new
            {
                message = "Request body is required."
            });
        }

        if (string.IsNullOrWhiteSpace(request.Version))
        {
            return Results.BadRequest(new
            {
                message = "Version is required."
            });
        }

        if (string.IsNullOrWhiteSpace(request.Platform))
        {
            return Results.BadRequest(new
            {
                message = "Platform is required."
            });
        }

        var result = await service.GetLatestReleaseIdAsync(
            request,
            cancellationToken);

        if (result is null)
        {
            return Results.NotFound(new
            {
                message = $"No release build found for Version '{request.Version}' and Platform '{request.Platform}'."
            });
        }

        return Results.Ok(result);
    })
    .RequireAuthorization("TelemetryJwt")
    .WithName("GetReleaseID")
    .WithTags("Telemetry");


// Logout endpoint
app.MapPost(
    "/account/logout",
    async (
        HttpContext context,
        IAntiforgery antiforgery) =>
    {
        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch (AntiforgeryValidationException)
        {
            return Results.BadRequest("Invalid logout request.");
        }

        await context.SignOutAsync(
            CookieAuthenticationDefaults.AuthenticationScheme);

        return Results.Redirect("/login");
    })
    .RequireAuthorization();

// Download build from Azure Blob Storage & log download history (only approved / release_builds)
app.MapGet(
    "/download-build/{buildId:int}",
    async Task<IResult> (
        int buildId,
        HttpContext httpContext,
        DbConnectionFactory dbFactory,
        ReleaseBuildService releaseBuildService,
        BuildDownloadService downloadService) =>
    {
        var userTeam = httpContext.User.FindFirst("Team")?.Value ?? string.Empty;
        var userRole = httpContext.User.FindFirst(ClaimTypes.Role)?.Value ?? string.Empty;
        var userName = httpContext.User.Identity?.Name
            ?? httpContext.User.FindFirst(ClaimTypes.Name)?.Value
            ?? "Unknown User";

        var userIdClaim = httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        int? userId = int.TryParse(userIdClaim, out var parsedUserId) ? parsedUserId : null;

        // Fetch build from public.release_builds (unapproved builds in approval_builds are not here)
        var build = await releaseBuildService.GetBuildDownloadAsync(buildId);

        if (build == null)
        {
            return Results.NotFound("Approved build file not found.");
        }

        await using var conn = await dbFactory.CreateConnectionAsync();
        var buildMeta = await conn.QueryFirstOrDefaultAsync<(string Version, int PlatformId, string PlatformName)?>(
            """
            SELECT
                rb.version AS Version,
                p.id AS PlatformId,
                p.name AS PlatformName
            FROM public.release_builds rb
            INNER JOIN public.platforms p ON p.id = rb.platform_id
            WHERE rb.id = @BuildId
            """,
            new { BuildId = buildId });

        if (buildMeta == null)
        {
            return Results.NotFound("Build is not available for release download.");
        }

        await downloadService.LogDownloadAsync(new BuildDownloadHistory
        {
            UserId = userId,
            DownloadedBy = userName,
            UserRole = userRole,
            BuildId = buildId,
            BuildVersion = buildMeta.Value.Version,
            PlatformId = buildMeta.Value.PlatformId,
            PlatformName = buildMeta.Value.PlatformName,
            DownloadedAt = DateTime.UtcNow
        });

        return Results.File(
            build.Value.FileStream,
            contentType: "application/octet-stream",
            fileDownloadName: build.Value.FileName);
    })
    .RequireAuthorization();

// Download Release Notes attachment from Azure Blob Storage
app.MapGet(
    "/download-release-notes/{buildId:int}",
    async (
        int buildId,
        ReleaseBuildService releaseBuildService) =>
    {
        var releaseNotes =
            await releaseBuildService.GetReleaseNotesDownloadAsync(buildId);

        if (releaseNotes == null)
        {
            return Results.NotFound(
                "Release Notes attachment not found.");
        }

        return Results.File(
            releaseNotes.Value.FileStream,
            contentType: "application/octet-stream",
            fileDownloadName: releaseNotes.Value.FileName);
    })
    .RequireAuthorization();

// Download Field Report screenshot from Azure Blob Storage
app.MapGet(
    "/download-field-report-attachment/{attachmentId:int}",
    async Task<IResult> (
        int attachmentId,
        FieldReportService fieldReportService,
        BlobStorageService blobStorageService) =>
    {
        var attachment =
            await fieldReportService.GetAttachmentAsync(attachmentId);

        if (attachment == null)
        {
            return Results.NotFound("Attachment not found.");
        }

        var stream =
            await blobStorageService.DownloadAsync(attachment.FilePath);

        if (stream == null)
        {
            return Results.NotFound("File not found in storage.");
        }

        var extension = Path.GetExtension(attachment.FileName)
            .ToLowerInvariant();

        var contentType = extension switch
        {
            ".png" => "image/png",
            ".jpg" => "image/jpeg",
            ".jpeg" => "image/jpeg",
            _ => "application/octet-stream"
        };

        return Results.File(
            stream,
            contentType,
            attachment.FileName);
    })
    .RequireAuthorization(policy =>
        policy.RequireRole("TechTeam", "OperationTeam"));

app.MapGet(
    "/view-field-report-response-attachment/{attachmentId:int}",
    async (
        int attachmentId,
        FieldReportService fieldReportService,
        BlobStorageService blobStorageService) =>
    {
        var attachment =
            await fieldReportService
                .GetResponseAttachmentByIdAsync(attachmentId);

        if (attachment == null)
            return Results.NotFound();

        if (!new[] { "image/png", "image/jpeg", "image/webp" }
            .Contains(attachment.ContentType))
        {
            return Results.BadRequest();
        }

        var stream =
            await blobStorageService.DownloadAsync(
                attachment.FilePath);

        if (stream == null)
            return Results.NotFound();

        return Results.File(
            stream,
            attachment.ContentType);
    })
    .RequireAuthorization();

app.MapGet("/logout-and-login", async (HttpContext context) =>
{
    var email = context.Request.Query["email"].ToString();

    // Keep your existing logout logic here
    await context.SignOutAsync(
        CookieAuthenticationDefaults.AuthenticationScheme);

    // Preserve email while redirecting
    var loginUrl = "/login";

    if (!string.IsNullOrWhiteSpace(email))
    {
        loginUrl += "?email=" + Uri.EscapeDataString(email);
    }

    context.Response.Redirect(loginUrl);
});

// Download unapproved/pending/rejected build from Azure Blob Storage for Team Admin & log download history once
app.MapGet(
    "/download-approval-build/{approvalBuildId:int}",
    async Task<IResult> (
        int approvalBuildId,
        HttpContext httpContext,
        ApprovalBuildService approvalBuildService,
        BlobStorageService blobStorageService,
        BuildDownloadService downloadService) =>
    {
        var user = httpContext.User;
        var isTeamAdmin = user.Identity?.IsAuthenticated == true
                          && user.IsInRole("Team Admin")
                          && !user.IsInRole("Team Member");

        if (!isTeamAdmin)
        {
            return Results.Forbid();
        }

        var approvalBuild = await approvalBuildService.GetByIdAsync(approvalBuildId);
        if (approvalBuild == null || string.IsNullOrWhiteSpace(approvalBuild.FilePath))
        {
            return Results.NotFound("Approval build file not found.");
        }

        var fileStream = await blobStorageService.DownloadAsync(approvalBuild.FilePath);
        if (fileStream == null)
        {
            return Results.NotFound("Build file not found in storage.");
        }

        var userRole = user.FindFirst(ClaimTypes.Role)?.Value ?? string.Empty;
        var userName = user.Identity?.Name
            ?? user.FindFirst(ClaimTypes.Name)?.Value
            ?? "Unknown User";

        var userIdClaim = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        int? userId = int.TryParse(userIdClaim, out var parsedUserId) ? parsedUserId : null;

        await downloadService.LogDownloadAsync(new BuildDownloadHistory
        {
            UserId = userId,
            DownloadedBy = userName,
            UserRole = userRole,
            BuildId = approvalBuild.Id,
            BuildVersion = approvalBuild.Version,
            PlatformId = approvalBuild.PlatformId,
            PlatformName = approvalBuild.PlatformName,
            DownloadedAt = DateTime.UtcNow
        });

        var downloadFileName = string.IsNullOrWhiteSpace(approvalBuild.FileName)
            ? Path.GetFileName(approvalBuild.FilePath)
            : approvalBuild.FileName;

        return Results.File(
            fileStream,
            contentType: "application/octet-stream",
            fileDownloadName: downloadFileName);
    })
    .RequireAuthorization(policy => policy.RequireRole("Team Admin"));

// [UPDATED] Crash telemetry ingestion endpoint protected by JWT Bearer policy
const int MaxCrashBatchSize = 50;

app.MapPost(
    "/api/telemetry/crashes",
    async Task<IResult> (
        HttpContext httpContext,
        CrashBatchRequest request,
        CrashTelemetryService service,
        CancellationToken cancellationToken) =>
    {
        if (request is null)
        {
            return Results.BadRequest(new
            {
                message = "Request body is required."
            });
        }

        if (request.BatchId == Guid.Empty)
        {
            return Results.BadRequest(new
            {
                message = "BatchId is required."
            });
        }

        if (string.IsNullOrWhiteSpace(request.DeviceId))
        {
            return Results.BadRequest(new
            {
                message = "DeviceId is required."
            });
        }

        if (request.Crashes is null || request.Crashes.Count == 0)
        {
            return Results.BadRequest(new
            {
                message = "At least one crash report is required."
            });
        }

        if (request.Crashes.Count > MaxCrashBatchSize)
        {
            return Results.BadRequest(new
            {
                message = $"Maximum batch size is {MaxCrashBatchSize}."
            });
        }

        try
        {
            var callerId = httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                            ?? httpContext.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;

            var response = await service.ProcessBatchAsync(
                request,
                cancellationToken,
                callerId);

            return Results.Ok(response);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Conflict(new
            {
                message = ex.Message
            });
        }
    })
    .RequireAuthorization("TelemetryJwt")
    .WithName("SubmitCrashReports")
    .WithTags("Telemetry");

// Blazor application
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

// [JWT ADDED] Request DTO for obtaining a JWT
public sealed record TelemetryTokenRequest(string Email, string Password);

// [GetReleaseID] Request DTO
public sealed record GetReleaseIdRequest(string Version,string Platform);

// [GetReleaseID] Response DTO
public sealed record GetReleaseIdResponse(int ReleaseId,string Version,string Platform,DateTime UploadedAt,string ReleaseType);