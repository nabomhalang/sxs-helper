using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Sxs.KeyServer;
using Sxs.Licensing;

// 명령줄 (서버 안에서 ssh 로만): keygen · keys new|list|revoke|restore
if (args.Length > 0 && Cli.Handles(args[0])) return await Cli.RunAsync(args);

var builder = WebApplication.CreateBuilder(args);
KeyServerSetup.AddServices(builder);
var app = builder.Build();
KeyServerSetup.Map(app);
await app.Services.GetRequiredService<IKeyStore>().EnsureSchemaAsync(CancellationToken.None);
await app.RunAsync();
return 0;

/// <summary>설정 (<c>Keys__…</c> · <c>Admin__…</c> 환경 변수 · appsettings).</summary>
public sealed class KeyServerOptions
{
    /// <summary>mysql (기본) · memory (시험 · 화면 손보기).</summary>
    public string Store { get; set; } = "mysql";
    public string Db { get; set; } = "";
    /// <summary>서명 비밀키 PEM 파일 (0600).</summary>
    public string SigningKey { get; set; } = "";
    public string Kid { get; set; } = "k1";
    /// <summary>IP 하나가 1분에 물을 수 있는 횟수.</summary>
    public int ActivatePerMinute { get; set; } = 20;
    /// <summary>믿는 앞단 (리버스 프록시) — 그곳이 준 X-Forwarded-For 만 쓴다.</summary>
    public string Proxies { get; set; } = "";
}

public sealed class AdminOptions
{
    public string Authority { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    /// <summary>들어올 수 있는 Authentik 사용자 sub (쉼표로 여럿).</summary>
    public string Allowed { get; set; } = "";
    /// <summary>로그인 쿠키를 푸는 열쇠를 두는 곳 (껐다 켜도 로그인이 풀리지 않게).</summary>
    public string KeysDir { get; set; } = "";
}

public static class KeyServerSetup
{
    public const string OwnerPolicy = "owner";
    public const string ActivateLimit = "activate";
    public const string NonceItem = "csp-nonce";
    public const int MaxActivateBody = 4096;

    public static void AddServices(WebApplicationBuilder builder)
    {
        var services = builder.Services;
        var keys = builder.Configuration.GetSection("Keys").Get<KeyServerOptions>() ?? new KeyServerOptions();
        var admin = builder.Configuration.GetSection("Admin").Get<AdminOptions>() ?? new AdminOptions();
        services.AddSingleton(keys);
        services.AddSingleton(admin);
        // 시험 · 명령줄이 먼저 넣은 것은 그대로 둔다 (TryAdd)
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IKeyStore>(_ => keys.Store == "memory" ? new MemoryKeyStore() : new MySqlKeyStore(keys.Db));
        services.TryAddSingleton(_ => keys.SigningKey.Length > 0
            ? LeaseSigner.FromPemFile(keys.SigningKey, keys.Kid)
            : throw new InvalidOperationException("Keys:SigningKey (서명 키 PEM 파일) 가 없어요"));
        services.TryAddSingleton<KeyDesk>();
        services.AddHostedService<AttemptSweeper>();      // 오래된 거절 기록은 하루 한 번 지운다
        // 한글을 &#x…; 로 바꾸지 않고 그대로 쓴다 (HTML 특수 글자는 여전히 바꾼다)
        services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
            o.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(System.Text.Unicode.UnicodeRanges.All));
        services.AddSingleton<Sxs.KeyServer.Pages.Admin.CreateTickets>();

        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
            o.KnownIPNetworks.Clear();
            o.KnownProxies.Clear();
            o.KnownProxies.Add(IPAddress.Loopback);
            o.KnownProxies.Add(IPAddress.IPv6Loopback);
            foreach (var proxy in keys.Proxies.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (IPAddress.TryParse(proxy, out var ip)) o.KnownProxies.Add(ip);
            o.ForwardLimit = 1;
        });

        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(ActivateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "?",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = keys.ActivatePerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });

        if (admin.KeysDir.Length > 0)
            services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(admin.KeysDir)).SetApplicationName("sxs-keys");

        var auth = services.AddAuthentication(o =>
        {
            o.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            o.DefaultChallengeScheme = admin.Authority.Length > 0 ? OpenIdConnectDefaults.AuthenticationScheme : CookieAuthenticationDefaults.AuthenticationScheme;
        }).AddCookie(o =>
        {
            o.Cookie.Name = "__Host-sxskeys";
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.Cookie.HttpOnly = true;
            o.ExpireTimeSpan = TimeSpan.FromDays(7);
            o.SlidingExpiration = true;
            o.LoginPath = "/admin/login";
            o.AccessDeniedPath = "/admin/denied";
        });
        if (admin.Authority.Length > 0)
        {
            auth.AddOpenIdConnect(o =>
            {
                o.Authority = admin.Authority;
                o.ClientId = admin.ClientId;
                o.ClientSecret = admin.ClientSecret;
                o.ResponseType = OpenIdConnectResponseType.Code;
                o.UsePkce = true;
                o.Scope.Clear();
                o.Scope.Add("openid");
                o.Scope.Add("profile");
                o.Scope.Add("email");
                o.SaveTokens = false;
                o.GetClaimsFromUserInfoEndpoint = false;
                o.MapInboundClaims = false;
                o.TokenValidationParameters.NameClaimType = "preferred_username";
                o.CallbackPath = "/admin/signin-oidc";
                o.SignedOutCallbackPath = "/admin/signout-oidc";
            });
        }

        var allowed = admin.Allowed.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
        services.AddAuthorizationBuilder().AddPolicy(OwnerPolicy, p => p
            .RequireAuthenticatedUser()
            .RequireAssertion(c => c.User.FindFirstValue("sub") is { } sub && allowed.Contains(sub)));

        services.AddRazorPages(o =>
        {
            o.Conventions.AuthorizeFolder("/Admin", OwnerPolicy);
            o.Conventions.AllowAnonymousToPage("/Admin/Login");
            o.Conventions.AllowAnonymousToPage("/Admin/Denied");
        });
        services.AddAntiforgery(o =>
        {
            o.Cookie.Name = "__Host-sxskeys-af";
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        });
    }

    public static void Map(WebApplication app)
    {
        app.UseForwardedHeaders();
        app.Use(async (http, next) =>
        {
            // Cloudflare 가 HTML 끝에 봇 확인 스크립트를 끼워 넣는다: CSP 에 nonce 가 있으면 그 값을 붙여 준다 (그래서 HTML 은 no-store)
            string nonce = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
            http.Items[NonceItem] = nonce;
            var h = http.Response.Headers;
            h.XContentTypeOptions = "nosniff";
            h.XFrameOptions = "DENY";
            h["Referrer-Policy"] = "same-origin";
            h["X-Robots-Tag"] = "noindex, nofollow";
            h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            h.ContentSecurityPolicy = $"default-src 'self'; img-src 'self' data:; style-src 'self'; script-src 'self' 'nonce-{nonce}'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self' {FormTargets(app)}";
            if (http.Request.Path.StartsWithSegments("/admin")) h.CacheControl = "no-store";
            await next();
        });
        app.UseStaticFiles();
        app.UseRouting();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapGet("/health", () => Results.Text("ok"));
        app.MapGet("/", () => Results.Redirect("/admin"));

        app.MapPost("/v1/activate", async (HttpRequest http, KeyDesk desk, CancellationToken ct) =>
        {
            // 몸통은 4KB 까지만 읽는다 (앱이 보내는 것은 200바이트쯤 · 앞단 프록시도 막는다)
            if (http.ContentLength > MaxActivateBody) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            var buffer = new byte[MaxActivateBody + 1];
            int read = 0, got;
            while (read < buffer.Length && (got = await http.Body.ReadAsync(buffer.AsMemory(read), ct)) > 0) read += got;
            if (read > MaxActivateBody) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            ActivateRequest? request;
            try { request = System.Text.Json.JsonSerializer.Deserialize<ActivateRequest>(buffer.AsSpan(0, read)); }
            catch (System.Text.Json.JsonException) { request = null; }
            if (request is null) return Results.BadRequest(new ActivateReply { Code = "bad_request" });
            return await desk.ActivateAsync(request, ct) switch
            {
                ActivateResult.Granted g => Results.Ok(new ActivateReply { Lease = g.Lease }),
                ActivateResult.Refused r => Results.Json(new ActivateReply { Code = DenialCodes.Of(r.Denial) }, statusCode: StatusCodes.Status403Forbidden),
                _ => Results.BadRequest(new ActivateReply { Code = "bad_request" }),
            };
        }).RequireRateLimiting(ActivateLimit).DisableAntiforgery();

        app.MapGet("/admin/signin", () => Results.Challenge(new AuthenticationProperties { RedirectUri = "/admin" }));

        app.MapRazorPages();
    }

    /// <summary>로그인 단추가 보내는 곳 (OIDC 로 넘어가는 폼 · CSP form-action).</summary>
    private static string FormTargets(WebApplication app)
    {
        var admin = app.Services.GetRequiredService<AdminOptions>();
        return Uri.TryCreate(admin.Authority, UriKind.Absolute, out var a) ? a.GetLeftPart(UriPartial.Authority) : "";
    }
}
