using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Penzy.Api.Data;

namespace Penzy.Api.Tests;

/// <summary>
/// The whole pipeline (routing, sign-in, JSON, errors, CORS) with the in-memory store.
/// Tokens are real JWTs, signed with a test key in place of the identity provider's.
/// </summary>
public class HttpTests : IClassFixture<HttpTests.Api>
{
    public const string Issuer = "https://issuer.test/v2.0";
    public const string Audience = "api://penzy-test";
    public const string Origin = "https://app.penzy.test";
    private static readonly SymmetricSecurityKey Key = new(new byte[32]);

    public sealed class Api : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production"); // as in the container
            builder.UseSetting("AUTH_ISSUER", Issuer);
            builder.UseSetting("AUTH_AUDIENCE", Audience);
            builder.UseSetting("CORS_ORIGIN", Origin);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IPenzyStore>();
                services.AddSingleton<IPenzyStore, InMemoryStore>();
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
                {
                    // No metadata download: the test key stands in for the issuer's keys.
                    o.Authority = null;
                    o.ConfigurationManager = null;
                    o.TokenValidationParameters.IssuerSigningKey = Key;
                });
            });
        }
    }

    private readonly Api _api;
    public HttpTests(Api api) => _api = api;

    private static string Token(string oid, string name = "Tester", string audience = Audience, string issuer = Issuer, DateTime? expires = null) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Subject = new ClaimsIdentity([new Claim("oid", oid), new Claim("name", name)]),
            NotBefore = DateTime.UtcNow.AddMinutes(-5),
            Expires = expires ?? DateTime.UtcNow.AddHours(1),
            SigningCredentials = new SigningCredentials(Key, SecurityAlgorithms.HmacSha256),
        });

    private HttpClient Client(string? token = null)
    {
        var client = _api.CreateClient();
        if (token is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    [Fact]
    public async Task Health_needs_no_token()
    {
        var response = await Client().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ok", (await Json(response)).GetProperty("status").GetString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-jwt")]
    public async Task No_or_bad_token_is_401_with_the_error_shape(string? token)
    {
        var response = await Client(token).GetAsync("/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("unauthorized", (await Json(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Tokens_for_another_audience_issuer_or_expired_are_refused()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client(Token("x", audience: "api://other")).GetAsync("/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client(Token("x", issuer: "https://evil.test")).GetAsync("/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Client(Token("x", expires: DateTime.UtcNow.AddMinutes(-10))).GetAsync("/me")).StatusCode);
    }

    [Fact]
    public async Task Me_comes_from_the_token()
    {
        var me = await Json(await Client(Token("oid-http-me", "Robin")).GetAsync("/me"));
        Assert.Equal("Robin", me.GetProperty("displayName").GetString());
        Assert.Equal(1, me.GetProperty("activeLevel").GetInt32());
        Assert.True(Guid.TryParse(me.GetProperty("id").GetString(), out _));
    }

    [Fact]
    public async Task Bad_input_is_400_with_the_error_shape()
    {
        var client = Client(Token("oid-http-400"));
        var response = await client.PatchAsJsonAsync("/me", new { timeZone = "Nowhere/Town" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await Json(response)).GetProperty("code").GetString());

        var broken = await client.PostAsync("/urges", new StringContent("{not json", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, broken.StatusCode);
        Assert.Equal("bad_request", (await Json(broken)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Check_in_returns_the_award_with_numeric_multiplier()
    {
        var client = Client(Token("oid-http-checkin"));
        var award = await client.PostAsync("/today/checkin", null);
        Assert.Equal(HttpStatusCode.OK, award.StatusCode);
        var body = await award.Content.ReadAsStringAsync();
        Assert.Contains("\"multiplier\":1,", body);
        Assert.Contains("\"awarded\":true", body);
    }

    [Fact]
    public async Task Reopening_an_unfinished_level_is_a_conflict()
    {
        var client = Client(Token("oid-http-reopen"));
        var response = await client.PostAsync("/roadmap/levels/1/reopen", null);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("level_not_done", (await Json(response)).GetProperty("code").GetString());

        // With a body saying what's left: same rule, and the body binds.
        var withBody = await client.PostAsJsonAsync("/roadmap/levels/1/reopen", new { progressCents = 40_000 });
        Assert.Equal(HttpStatusCode.Conflict, withBody.StatusCode);
    }

    [Fact]
    public async Task Urge_round_trip()
    {
        var client = Client(Token("oid-http-urge"));
        var parsed = await Json(await client.PostAsJsonAsync("/urges/parse", new { transcript = "buy a jacket, two thousand dollars" }));
        Assert.Equal("Jacket", parsed.GetProperty("item").GetString());
        Assert.Equal(200_000, parsed.GetProperty("priceCents").GetInt64());

        var created = await client.PostAsJsonAsync("/urges", new { item = "Jacket", priceCents = 200_000 });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await Json(created)).GetProperty("id").GetString();
        Assert.Equal($"/urges/{id}", created.Headers.Location?.ToString());

        var early = await client.PostAsJsonAsync($"/urges/{id}/decision", new { decision = "skip" });
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        Assert.Equal("still_waiting", (await Json(early)).GetProperty("code").GetString());

        var missing = await client.PostAsJsonAsync($"/urges/{Guid.NewGuid()}/decision", new { decision = "cancel" });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        var list = await Json(await client.GetAsync("/urges?status=waiting"));
        Assert.Equal(1, list.GetArrayLength());
    }

    [Fact]
    public async Task Invite_and_redeem_over_http()
    {
        var owner = Client(Token("oid-http-owner", "Owner"));
        var friend = Client(Token("oid-http-friend", "Friend"));

        var created = await owner.PostAsync("/circle/invites", null);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var code = (await Json(created)).GetProperty("code").GetString();

        var redeemed = await Json(await friend.PostAsync($"/circle/invites/{code}/redeem", null));
        Assert.Equal("Owner", redeemed.GetProperty("displayName").GetString());
        Assert.False(redeemed.TryGetProperty("progressCents", out _));

        var ownerId = redeemed.GetProperty("userId").GetString();
        Assert.Equal(HttpStatusCode.OK, (await friend.GetAsync($"/circle/people/{ownerId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await friend.DeleteAsync($"/circle/people/{ownerId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await friend.GetAsync($"/circle/people/{ownerId}")).StatusCode);
    }

    [Fact]
    public async Task Unknown_route_is_404_with_the_error_shape()
    {
        var response = await Client(Token("oid-http-404")).GetAsync("/nope");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("not_found", (await Json(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Cors_allows_only_the_web_apps_origin()
    {
        async Task<HttpResponseMessage> Preflight(string origin)
        {
            var request = new HttpRequestMessage(HttpMethod.Options, "/me");
            request.Headers.Add("Origin", origin);
            request.Headers.Add("Access-Control-Request-Method", "GET");
            request.Headers.Add("Access-Control-Request-Headers", "authorization");
            return await Client().SendAsync(request);
        }

        var ok = await Preflight(Origin);
        Assert.Equal(Origin, ok.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.False((await Preflight("https://evil.test")).Headers.Contains("Access-Control-Allow-Origin"));
    }
}

/// <summary>Without AUTH_ISSUER and AUTH_AUDIENCE the API refuses everything but /health.</summary>
public class UnconfiguredAuthTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _api;
    public UnconfiguredAuthTests(WebApplicationFactory<Program> api) => _api = api;

    [Fact]
    public async Task Fails_closed()
    {
        var client = _api.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/me")).StatusCode);
    }
}
