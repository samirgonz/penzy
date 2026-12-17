using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Data.SqlClient;
using Penzy.Api;
using Penzy.Api.Data;
using Penzy.Api.Errors;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(k => k.AddServerHeader = false);

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<SqlConnectionFactory>();
builder.Services.AddSingleton<IPenzyStore, SqlPenzyStore>();
builder.Services.AddScoped<PenzyService>();

// ---- sign-in -------------------------------------------------------------------------
// Tokens come from the app's identity provider (AUTH_ISSUER) for this API (AUTH_AUDIENCE).
// Settings are read when the app starts, not here, so every configuration source counts.
// Without both, no token can be validated and every call but /health gets 401: the API
// fails closed.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IConfiguration>((o, cfg) =>
    {
        o.MapInboundClaims = false; // keep "oid", "sub" and "name" as they are in the token
        var issuer = cfg["AUTH_ISSUER"];
        var audience = cfg["AUTH_AUDIENCE"];
        if (!string.IsNullOrWhiteSpace(issuer) && !string.IsNullOrWhiteSpace(audience))
        {
            o.Authority = issuer;
            o.TokenValidationParameters.ValidIssuer = issuer;
            o.TokenValidationParameters.ValidAudience = audience;
        }
        o.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                await WriteError(context.Response, StatusCodes.Status401Unauthorized, "unauthorized", "Sign in first.");
            },
        };
    });

builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// ---- CORS: only the web app's origin ------------------------------------------------
builder.Services.AddCors();
builder.Services.AddOptions<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>()
    .Configure<IConfiguration>((o, cfg) => o.AddDefaultPolicy(p =>
    {
        var origin = cfg["CORS_ORIGIN"];
        if (!string.IsNullOrWhiteSpace(origin))
            p.WithOrigins(origin.TrimEnd('/')).AllowAnyHeader().WithMethods("GET", "POST", "PUT", "PATCH", "DELETE");
    }));

var app = builder.Build();

if (string.IsNullOrWhiteSpace(app.Configuration["AUTH_ISSUER"]) || string.IsNullOrWhiteSpace(app.Configuration["AUTH_AUDIENCE"]))
    app.Logger.LogWarning("AUTH_ISSUER or AUTH_AUDIENCE isn't set: every request but /health gets 401.");

// ---- errors: always the Error schema ----------------------------------------------------
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var (status, code, message) = error switch
    {
        ApiException e => (e.Status, e.Code, e.Message),
        BadHttpRequestException e => (StatusCodes.Status400BadRequest, "bad_request", e.InnerException is JsonException ? "The request body isn't valid JSON for this call." : e.Message),
        // 40613: the serverless database is resuming from auto-pause. The app retries.
        SqlException { Number: 40613 } => (StatusCodes.Status503ServiceUnavailable, "database_waking_up", "The database is starting; try again in a minute."),
        _ => (StatusCodes.Status500InternalServerError, "internal_error", "Something went wrong."),
    };
    if (status >= 500)
        app.Logger.LogError(error, "Request failed: {Method} {Path}", context.Request.Method, context.Request.Path);
    if (status == StatusCodes.Status503ServiceUnavailable) context.Response.Headers.RetryAfter = "30";
    await WriteError(context.Response, status, code, message);
}));

app.UseStatusCodePages(async context =>
{
    var response = context.HttpContext.Response;
    if (response.HasStarted || response.ContentLength > 0 || response.ContentType is not null) return;
    var (code, message) = response.StatusCode switch
    {
        400 => ("bad_request", "The request isn't valid for this call."),
        404 => ("not_found", "Not found."),
        405 => ("method_not_allowed", "Method not allowed."),
        403 => ("forbidden", "Not allowed."),
        415 => ("unsupported_media_type", "Send JSON (Content-Type: application/json)."),
        _ => ("error", "Request failed."),
    };
    await WriteError(response, response.StatusCode, code, message);
});

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapPenzyEndpoints();

app.Run();

static Task WriteError(HttpResponse response, int status, string code, string message)
{
    response.StatusCode = status;
    return response.WriteAsJsonAsync(new ApiError(code, message), new JsonSerializerOptions(JsonSerializerDefaults.Web));
}

/// <summary>Lets the tests start the app with WebApplicationFactory.</summary>
public partial class Program;
