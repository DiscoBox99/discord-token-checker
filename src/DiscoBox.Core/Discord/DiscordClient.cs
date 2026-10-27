using System.Net;
using System.Text;
using System.Text.Json;
using DiscoBox.Core.Logging;
using DiscoBox.Core.Models;
using DiscoBox.Core.Net;

namespace DiscoBox.Core.Discord;

public class DiscordProfile
{
    public string Id { get; set; } = "";

    public string Username { get; set; } = "";

    public string? Avatar { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public bool MfaEnabled { get; set; }

    public bool Verified { get; set; }

    public int PremiumType { get; set; }

    public int Flags { get; set; }

    public string? Locale { get; set; }
}

public class CheckResult
{
    public AccountStatus Status { get; init; }

    public DiscordProfile? Profile { get; init; }

    public int? StatusCode { get; init; }

    public string? Error { get; init; }

    public TimeSpan Elapsed { get; init; }
}

public class GuildInfo
{
    public string Id { get; init; } = "";

    public string Name { get; init; } = "";

    public bool Owner { get; init; }
}

public class GuildsResult
{
    public IReadOnlyList<GuildInfo> Guilds { get; init; } = Array.Empty<GuildInfo>();

    public int? StatusCode { get; init; }

    public string? Error { get; init; }

    public TimeSpan Elapsed { get; init; }
}

public class SendResult
{
    public bool Ok { get; init; }

    public bool CaptchaRequired { get; init; }

    public int? StatusCode { get; init; }

    public string? MessageId { get; init; }

    public double? RetryAfterSeconds { get; init; }

    public bool GlobalRateLimit { get; init; }

    public string? Error { get; init; }

    public TimeSpan Elapsed { get; init; }
}

public class JoinResult
{
    public bool Ok { get; init; }

    public bool AlreadyMember { get; init; }

    public bool CaptchaRequired { get; init; }

    public int? StatusCode { get; init; }

    public string? GuildId { get; init; }

    public string? Error { get; init; }

    public TimeSpan Elapsed { get; init; }
}

public class ChannelInfo
{
    public string Id { get; init; } = "";

    public string Name { get; init; } = "";

    public int Type { get; init; }

    public string ParentId { get; init; } = "";

    public long Permissions { get; set; }

    public bool HasPermissions { get; set; }

    public List<OverwriteInfo> Overwrites { get; set; } = new();

    public bool IsText => Type == 0;

    // VIEW_CHANNEL (0x400) + SEND_MESSAGES (0x800)
    public bool IsSendable => IsText &&
                              (Permissions & 0x400) != 0 &&
                              (Permissions & 0x800) != 0;
}

public class ChannelsResult
{
    public IReadOnlyList<ChannelInfo> Channels { get; init; } = Array.Empty<ChannelInfo>();

    public int? StatusCode { get; init; }

    public string? Error { get; init; }

    public TimeSpan Elapsed { get; init; }
}

public class GuildDetailResult
{
    public GuildDetail? Detail { get; init; }

    public int? StatusCode { get; init; }

    public string? Error { get; init; }
}

public class MemberResult
{
    public MemberInfo? Member { get; init; }

    public int? StatusCode { get; init; }

    public string? Error { get; init; }
}

public class RelationshipsResult
{
    public int Friends { get; init; }

    public int? StatusCode { get; init; }

    public string? Error { get; init; }
}

public class DiscordClient
{
    private const string Source = "discord";

    // what the real web client sends with every request; without it the API
    // treats calls as an outdated app (measured: invite joins get captcha-gated
    // with "You need to update your app")
    private static readonly string SuperProperties = Convert.ToBase64String(Encoding.UTF8.GetBytes(
        "{\"os\":\"Windows\",\"browser\":\"Chrome\",\"device\":\"\",\"system_locale\":\"en-US\"," +
        "\"browser_user_agent\":\"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36\"," +
        "\"browser_version\":\"126.0.0.0\",\"os_version\":\"10\",\"referrer\":\"\",\"referring_domain\":\"\"," +
        "\"referrer_current\":\"\",\"referring_domain_current\":\"\",\"release_channel\":\"stable\"," +
        "\"client_build_number\":352136,\"client_event_source\":null}"));

    private readonly FileLogger logger;
    private readonly string baseUrl;

    public DiscordClient(FileLogger logger, string baseUrl = "https://discord.com/api/v9")
    {
        this.logger = logger;
        this.baseUrl = baseUrl.TrimEnd('/');
    }

    public async Task<CheckResult> CheckAccountAsync(string token, ProxyEndpoint? proxy,
        int timeoutSeconds = 20, CancellationToken token2 = default)
    {
        var url = $"{baseUrl}/users/@me";
        var started = DateTime.UtcNow;
        logger.Info(Source, $"GET {url} via {(proxy?.MaskedUrl ?? "direct")}");

        try
        {
            using var client = HttpFactory.Create(proxy, timeoutSeconds);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            AddHeaders(request, token);

            using var response = await client.SendAsync(request, token2);
            var body = await response.Content.ReadAsStringAsync(token2);
            var elapsed = DateTime.UtcNow - started;
            var result = Map((int)response.StatusCode, body, elapsed);
            logger.Info(Source,
                $"GET {url} -> {(int)response.StatusCode} {result.Status} in {elapsed.TotalMilliseconds:F0} ms");
            return result;
        }
        catch (Exception exception)
        {
            var elapsed = DateTime.UtcNow - started;
            logger.Error(Source, $"GET {url} failed after {elapsed.TotalMilliseconds:F0} ms", exception);
            return new CheckResult
            {
                Status = AccountStatus.Error,
                Error = exception.Message,
                Elapsed = elapsed,
            };
        }
    }

    public async Task<GuildsResult> GetGuildsAsync(string token, ProxyEndpoint? proxy,
        int timeoutSeconds = 20, CancellationToken ct = default)
    {
        var url = $"{baseUrl}/users/@me/guilds";
        var started = DateTime.UtcNow;
        logger.Info(Source, $"GET {url} via {(proxy?.MaskedUrl ?? "direct")}");

        try
        {
            using var client = HttpFactory.Create(proxy, timeoutSeconds);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            AddHeaders(request, token);

            using var response = await client.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            var elapsed = DateTime.UtcNow - started;
            logger.Info(Source,
                $"GET {url} -> {(int)response.StatusCode} in {elapsed.TotalMilliseconds:F0} ms");

            if ((int)response.StatusCode != 200)
            {
                return new GuildsResult
                {
                    StatusCode = (int)response.StatusCode,
                    Error = BodyMessage(body) ?? $"unexpected status {(int)response.StatusCode}",
                    Elapsed = elapsed,
                };
            }

            return new GuildsResult
            {
                Guilds = ParseGuilds(body),
                StatusCode = 200,
                Elapsed = elapsed,
            };
        }
        catch (Exception exception)
        {
            var elapsed = DateTime.UtcNow - started;
            logger.Error(Source, $"GET {url} failed after {elapsed.TotalMilliseconds:F0} ms", exception);
            return new GuildsResult { Error = exception.Message, Elapsed = elapsed };
        }
    }

    public async Task<SendResult> SendMessageAsync(string token, ProxyEndpoint? proxy,
        string channelId, string content, int timeoutSeconds = 20, CancellationToken ct = default)
    {
        var url = $"{baseUrl}/channels/{channelId}/messages";
        var started = DateTime.UtcNow;
        logger.Info(Source,
            $"POST {url} via {(proxy?.MaskedUrl ?? "direct")} contentLen={content.Length}");

        try
        {
            using var client = HttpFactory.Create(proxy, timeoutSeconds);
            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            AddHeaders(request, token);
            request.Content = new StringContent(
                JsonSerializer.Serialize(new { content }), Encoding.UTF8, "application/json");

            using var response = await client.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            var elapsed = DateTime.UtcNow - started;
            var result = MapSend((int)response.StatusCode, body, elapsed);
            logger.Info(Source,
                $"POST {url} -> {(int)response.StatusCode} ok={result.Ok} " +
                $"retryAfter={result.RetryAfterSeconds?.ToString("0.###") ?? "-"} " +
                $"in {elapsed.TotalMilliseconds:F0} ms");
            return result;
        }
        catch (Exception exception)
        {
            var elapsed = DateTime.UtcNow - started;
            logger.Error(Source, $"POST {url} failed after {elapsed.TotalMilliseconds:F0} ms", exception);
            return new SendResult { Error = exception.Message, Elapsed = elapsed };
        }
    }

    public async Task<JoinResult> JoinInviteAsync(string token, ProxyEndpoint? proxy,
        string inviteCode, int timeoutSeconds = 20, CancellationToken ct = default)
    {
        var url = $"{baseUrl}/invites/{inviteCode}";
        var started = DateTime.UtcNow;
        logger.Info(Source, $"POST {url} via {(proxy?.MaskedUrl ?? "direct")}");

        try
        {
            using var client = HttpFactory.Create(proxy, timeoutSeconds);
            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            AddHeaders(request, token);
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");

            using var response = await client.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            var elapsed = DateTime.UtcNow - started;
            var result = MapJoin((int)response.StatusCode, body, elapsed);
            logger.Info(Source,
                $"POST {url} -> {(int)response.StatusCode} ok={result.Ok} " +
                $"already={result.AlreadyMember} in {elapsed.TotalMilliseconds:F0} ms");
            return result;
        }
        catch (Exception exception)
        {
            var elapsed = DateTime.UtcNow - started;
            logger.Error(Source, $"POST {url} failed after {elapsed.TotalMilliseconds:F0} ms", exception);
            return new JoinResult { Error = exception.Message, Elapsed = elapsed };
        }
    }

    public async Task<ChannelsResult> GetGuildChannelsAsync(string token, ProxyEndpoint? proxy,
        string guildId, int timeoutSeconds = 20, CancellationToken ct = default)
    {
        var url = $"{baseUrl}/guilds/{guildId}/channels";
        var started = DateTime.UtcNow;
        logger.Info(Source, $"GET {url} via {(proxy?.MaskedUrl ?? "direct")}");

        try
        {
            using var client = HttpFactory.Create(proxy, timeoutSeconds);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            AddHeaders(request, token);

            using var response = await client.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            var elapsed = DateTime.UtcNow - started;
            logger.Info(Source,
                $"GET {url} -> {(int)response.StatusCode} in {elapsed.TotalMilliseconds:F0} ms");

            if ((int)response.StatusCode != 200)
            {
                return new ChannelsResult
                {
                    StatusCode = (int)response.StatusCode,
                    Error = BodyMessage(body) ?? $"unexpected status {(int)response.StatusCode}",
                    Elapsed = elapsed,
                };
            }

            return new ChannelsResult
            {
                Channels = ParseChannels(body),
                StatusCode = 200,
                Elapsed = elapsed,
            };
        }
        catch (Exception exception)
        {
            var elapsed = DateTime.UtcNow - started;
            logger.Error(Source, $"GET {url} failed after {elapsed.TotalMilliseconds:F0} ms", exception);
            return new ChannelsResult { Error = exception.Message, Elapsed = elapsed };
        }
    }

    public async Task<GuildDetailResult> GetGuildAsync(string token, ProxyEndpoint? proxy,
        string guildId, int timeoutSeconds = 20, CancellationToken ct = default)
    {
        var url = $"{baseUrl}/guilds/{guildId}";
        try
        {
            using var client = HttpFactory.Create(proxy, timeoutSeconds);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            AddHeaders(request, token);

            using var response = await client.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if ((int)response.StatusCode != 200)
            {
                return new GuildDetailResult
                {
                    StatusCode = (int)response.StatusCode,
                    Error = BodyMessage(body) ?? $"unexpected status {(int)response.StatusCode}",
                };
            }

            return new GuildDetailResult { Detail = ParseGuildDetail(body), StatusCode = 200 };
        }
        catch (Exception exception)
        {
            logger.Error(Source, $"GET {url} failed", exception);
            return new GuildDetailResult { Error = exception.Message };
        }
    }

    public async Task<SendResult> ReadChannelAsync(string token, ProxyEndpoint? proxy,
        string channelId, int limit = 10, int timeoutSeconds = 20, CancellationToken ct = default)
    {
        var url = $"{baseUrl}/channels/{channelId}/messages?limit={limit}";
        var started = DateTime.UtcNow;
        try
        {
            using var client = HttpFactory.Create(proxy, timeoutSeconds);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            AddHeaders(request, token);

            using var response = await client.SendAsync(request, ct);
            await response.Content.ReadAsStringAsync(ct);
            var elapsed = DateTime.UtcNow - started;
            return new SendResult
            {
                Ok = (int)response.StatusCode == 200,
                StatusCode = (int)response.StatusCode,
                Elapsed = elapsed,
            };
        }
        catch (Exception exception)
        {
            logger.Error(Source, $"GET {url} failed", exception);
            return new SendResult { Error = exception.Message, Elapsed = DateTime.UtcNow - started };
        }
    }

    public async Task<SendResult> StartTypingAsync(string token, ProxyEndpoint? proxy,
        string channelId, int timeoutSeconds = 15, CancellationToken ct = default)
    {
        var url = $"{baseUrl}/channels/{channelId}/typing";
        var started = DateTime.UtcNow;
        try
        {
            using var client = HttpFactory.Create(proxy, timeoutSeconds);
            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            AddHeaders(request, token);
            request.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");

            using var response = await client.SendAsync(request, ct);
            await response.Content.ReadAsStringAsync(ct);
            var elapsed = DateTime.UtcNow - started;
            return new SendResult
            {
                Ok = (int)response.StatusCode is 200 or 204,
                StatusCode = (int)response.StatusCode,
                Elapsed = elapsed,
            };
        }
        catch (Exception exception)
        {
            logger.Error(Source, $"POST {url} failed", exception);
            return new SendResult { Error = exception.Message, Elapsed = DateTime.UtcNow - started };
        }
    }

    public async Task<SendResult> CreateDmChannelAsync(string token, ProxyEndpoint? proxy,
        string recipientId, int timeoutSeconds = 20, CancellationToken ct = default)
    {
        var url = $"{baseUrl}/users/@me/channels";
        var started = DateTime.UtcNow;
        try
        {
            using var client = HttpFactory.Create(proxy, timeoutSeconds);
            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            AddHeaders(request, token);
            request.Content = new StringContent(
                $"{{\"recipient_id\":\"{recipientId}\"}}", System.Text.Encoding.UTF8, "application/json");

            using var response = await client.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            var elapsed = DateTime.UtcNow - started;
            if ((int)response.StatusCode is not (200 or 201))
            {
                return new SendResult
                {
                    StatusCode = (int)response.StatusCode,
                    Error = BodyMessage(body) ?? $"unexpected status {(int)response.StatusCode}",
                    Elapsed = elapsed,
                };
            }

            string? channelId = null;
            try
            {
                using var document = JsonDocument.Parse(body);
                if (document.RootElement.TryGetProperty("id", out var id))
                {
                    channelId = id.GetString();
                }
            }
            catch (JsonException)
            {
            }

            return new SendResult
            {
                Ok = channelId is not null,
                MessageId = channelId,
                StatusCode = (int)response.StatusCode,
                Elapsed = elapsed,
            };
        }
        catch (Exception exception)
        {
            logger.Error(Source, $"POST {url} failed", exception);
            return new SendResult { Error = exception.Message, Elapsed = DateTime.UtcNow - started };
        }
    }

    public async Task<RelationshipsResult> GetRelationshipsAsync(string token, ProxyEndpoint? proxy,
        int timeoutSeconds = 20, CancellationToken ct = default)
    {
        var url = $"{baseUrl}/users/@me/relationships";
        try
        {
            using var client = HttpFactory.Create(proxy, timeoutSeconds);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            AddHeaders(request, token);

            using var response = await client.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if ((int)response.StatusCode != 200)
            {
                return new RelationshipsResult
                {
                    StatusCode = (int)response.StatusCode,
                    Error = BodyMessage(body) ?? $"unexpected status {(int)response.StatusCode}",
                };
            }

            return new RelationshipsResult { Friends = ParseFriendCount(body), StatusCode = 200 };
        }
        catch (Exception exception)
        {
            logger.Error(Source, $"GET {url} failed", exception);
            return new RelationshipsResult { Error = exception.Message };
        }
    }

    public async Task<MemberResult> GetCurrentMemberAsync(string token, ProxyEndpoint? proxy,
        string guildId, int timeoutSeconds = 20, CancellationToken ct = default)    {
        var url = $"{baseUrl}/users/@me/guilds/{guildId}/member";
        try
        {
            using var client = HttpFactory.Create(proxy, timeoutSeconds);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            AddHeaders(request, token);

            using var response = await client.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if ((int)response.StatusCode != 200)
            {
                return new MemberResult
                {
                    StatusCode = (int)response.StatusCode,
                    Error = BodyMessage(body) ?? $"unexpected status {(int)response.StatusCode}",
                };
            }

            return new MemberResult { Member = ParseMember(body), StatusCode = 200 };
        }
        catch (Exception exception)
        {
            logger.Error(Source, $"GET {url} failed", exception);
            return new MemberResult { Error = exception.Message };
        }
    }

    private static void AddHeaders(HttpRequestMessage request, string token)
    {
        request.Headers.TryAddWithoutValidation("Authorization", token);
        request.Headers.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36");
        request.Headers.TryAddWithoutValidation("Accept", "application/json");
        request.Headers.TryAddWithoutValidation("X-Super-Properties", SuperProperties);
    }

    private static bool HasCaptcha(string body) =>
        body.Contains("captcha_sitekey", StringComparison.Ordinal) ||
        body.Contains("captcha_key", StringComparison.Ordinal);

    private SendResult MapSend(int statusCode, string body, TimeSpan elapsed)
    {
        switch (statusCode)
        {
            case 200:
                string? messageId = null;
                try
                {
                    using var sent = JsonDocument.Parse(body);
                    if (sent.RootElement.TryGetProperty("id", out var id))
                    {
                        messageId = id.GetString();
                    }
                }
                catch (JsonException)
                {
                }
                return new SendResult
                {
                    Ok = true,
                    StatusCode = statusCode,
                    MessageId = messageId,
                    Elapsed = elapsed,
                };
            case 429:
                double retryAfter = 5;
                var global = false;
                try
                {
                    using var limited = JsonDocument.Parse(body);
                    if (limited.RootElement.TryGetProperty("retry_after", out var after) &&
                        after.ValueKind == JsonValueKind.Number)
                    {
                        retryAfter = after.GetDouble();
                    }
                    global = limited.RootElement.TryGetProperty("global", out var isGlobal) &&
                             isGlobal.ValueKind == JsonValueKind.True;
                }
                catch (JsonException)
                {
                }
                logger.Info(Source, $"rate limited, retry_after={retryAfter:0.###}s global={global}");
                return new SendResult
                {
                    StatusCode = statusCode,
                    RetryAfterSeconds = retryAfter,
                    GlobalRateLimit = global,
                    Error = "rate limited",
                    Elapsed = elapsed,
                };
            case 401:
                return new SendResult
                {
                    StatusCode = statusCode,
                    Error = "invalid token",
                    Elapsed = elapsed,
                };
            case 403:
                return new SendResult
                {
                    StatusCode = statusCode,
                    Error = BodyMessage(body) ?? "forbidden (missing access or locked)",
                    Elapsed = elapsed,
                };
            case 404:
                return new SendResult
                {
                    StatusCode = statusCode,
                    Error = "channel not found",
                    Elapsed = elapsed,
                };
            default:
                if (HasCaptcha(body))
                {
                    return new SendResult
                    {
                        StatusCode = statusCode,
                        CaptchaRequired = true,
                        Error = "captcha required",
                        Elapsed = elapsed,
                    };
                }
                return new SendResult
                {
                    StatusCode = statusCode,
                    Error = $"unexpected status {statusCode}: {Truncate(body)}",
                    Elapsed = elapsed,
                };
        }
    }

    private JoinResult MapJoin(int statusCode, string body, TimeSpan elapsed)
    {
        switch (statusCode)
        {
            case 200:
                string? guildId = null;
                try
                {
                    using var document = JsonDocument.Parse(body);
                    var root = document.RootElement;
                    if (root.TryGetProperty("guild", out var guild) &&
                        guild.TryGetProperty("id", out var id))
                    {
                        guildId = id.GetString();
                    }
                }
                catch (JsonException)
                {
                }
                return new JoinResult
                {
                    Ok = true,
                    StatusCode = statusCode,
                    GuildId = guildId,
                    Elapsed = elapsed,
                };
            case 400 when HasCaptcha(body):
                // measured 2026-11-05: tokens of all three test accounts were
                // invalidated right after a captcha-gated join attempt — never
                // retry this, surface it and stop touching the account
                return new JoinResult
                {
                    StatusCode = statusCode,
                    CaptchaRequired = true,
                    Error = "hcaptcha required to join (account may get locked, aborting)",
                    Elapsed = elapsed,
                };
            case 400 when (BodyMessage(body) ?? "").Contains("already", StringComparison.OrdinalIgnoreCase):
                return new JoinResult
                {
                    Ok = true,
                    AlreadyMember = true,
                    StatusCode = statusCode,
                    Error = BodyMessage(body),
                    Elapsed = elapsed,
                };
            case 401:
                return new JoinResult
                {
                    StatusCode = statusCode,
                    Error = "invalid token",
                    Elapsed = elapsed,
                };
            default:
                return new JoinResult
                {
                    StatusCode = statusCode,
                    Error = BodyMessage(body) ?? $"unexpected status {statusCode}: {Truncate(body)}",
                    Elapsed = elapsed,
                };
        }
    }

    private static IReadOnlyList<ChannelInfo> ParseChannels(string body)
    {
        var channels = new List<ChannelInfo>();
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return channels;
            }

            foreach (var element in document.RootElement.EnumerateArray())
            {
                long permissions = 0;
                var hasPermissions = false;
                if (element.TryGetProperty("permissions", out var perms))
                {
                    if (perms.ValueKind == JsonValueKind.String)
                    {
                        hasPermissions = long.TryParse(perms.GetString(), out permissions);
                    }
                    else if (perms.ValueKind == JsonValueKind.Number)
                    {
                        permissions = perms.GetInt64();
                        hasPermissions = true;
                    }
                }

                var overwrites = new List<OverwriteInfo>();
                if (element.TryGetProperty("permission_overwrites", out var list) &&
                    list.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in list.EnumerateArray())
                    {
                        overwrites.Add(new OverwriteInfo
                        {
                            Id = item.TryGetProperty("id", out var oid) ? oid.GetString() ?? "" : "",
                            Type = item.TryGetProperty("type", out var otype) &&
                                   otype.ValueKind == JsonValueKind.Number ? otype.GetInt32() : 0,
                            Allow = ParseLong(item, "allow"),
                            Deny = ParseLong(item, "deny"),
                        });
                    }
                }

                channels.Add(new ChannelInfo
                {
                    Id = element.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "",
                    Name = element.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "",
                    Type = element.TryGetProperty("type", out var type) &&
                           type.ValueKind == JsonValueKind.Number ? type.GetInt32() : -1,
                    ParentId = element.TryGetProperty("parent_id", out var parent) &&
                               parent.ValueKind == JsonValueKind.String
                        ? parent.GetString() ?? ""
                        : "",
                    Permissions = permissions,
                    HasPermissions = hasPermissions,
                    Overwrites = overwrites,
                });
            }
        }
        catch (JsonException)
        {
        }

        return channels;
    }

    private static long ParseLong(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value))
        {
            return 0;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => long.TryParse(value.GetString(), out var parsed) ? parsed : 0,
            JsonValueKind.Number => value.GetInt64(),
            _ => 0,
        };
    }

    private static GuildDetail ParseGuildDetail(string body)
    {
        var roles = new List<RoleInfo>();
        var detail = new GuildDetail();
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            detail = new GuildDetail
            {
                Id = root.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "",
                OwnerId = root.TryGetProperty("owner_id", out var owner) ? owner.GetString() ?? "" : "",
                Roles = roles,
            };

            if (root.TryGetProperty("roles", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    roles.Add(new RoleInfo
                    {
                        Id = item.TryGetProperty("id", out var rid) ? rid.GetString() ?? "" : "",
                        Permissions = ParseLong(item, "permissions"),
                    });
                }
            }
        }
        catch (JsonException)
        {
        }

        return detail;
    }

    private static int ParseFriendCount(string body)
    {
        var friends = 0;
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return 0;
            }

            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (element.TryGetProperty("type", out var type) &&
                    type.ValueKind == JsonValueKind.Number && type.GetInt32() == 1)
                {
                    friends++;
                }
            }
        }
        catch (JsonException)
        {
        }

        return friends;
    }

    private static MemberInfo ParseMember(string body)
    {
        var roleIds = new List<string>();
        var member = new MemberInfo();
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            member = new MemberInfo
            {
                UserId = root.TryGetProperty("user", out var user) &&
                         user.TryGetProperty("id", out var userId)
                    ? userId.GetString() ?? ""
                    : "",
                RoleIds = roleIds,
            };

            if (root.TryGetProperty("roles", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                    {
                        roleIds.Add(item.GetString() ?? "");
                    }
                }
            }
        }
        catch (JsonException)
        {
        }

        return member;
    }

    private static IReadOnlyList<GuildInfo> ParseGuilds(string body)
    {
        var guilds = new List<GuildInfo>();
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return guilds;
            }

            foreach (var element in document.RootElement.EnumerateArray())
            {
                guilds.Add(new GuildInfo
                {
                    Id = element.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "",
                    Name = element.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "",
                    Owner = element.TryGetProperty("owner", out var owner) && owner.ValueKind == JsonValueKind.True,
                });
            }
        }
        catch (JsonException)
        {
        }

        return guilds;
    }

    private static string? BodyMessage(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("message", out var message) &&
                message.ValueKind == JsonValueKind.String)
            {
                return message.GetString();
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    private static string Truncate(string text, int max = 200) =>
        text.Length <= max ? text : text[..max] + "…";

    private CheckResult Map(int statusCode, string body, TimeSpan elapsed)
    {
        switch (statusCode)
        {
            case 200:
                return new CheckResult
                {
                    Status = AccountStatus.Valid,
                    Profile = ParseProfile(body),
                    StatusCode = statusCode,
                    Elapsed = elapsed,
                };
            case 401:
                return new CheckResult { Status = AccountStatus.Invalid, StatusCode = statusCode, Elapsed = elapsed };
            case 403:
                return new CheckResult { Status = AccountStatus.Locked, StatusCode = statusCode, Elapsed = elapsed };
            case 429:
                // TODO read retry_after from the body and sleep exactly that instead of guessing later
                return new CheckResult
                {
                    Status = AccountStatus.RateLimited,
                    StatusCode = statusCode,
                    Elapsed = elapsed,
                };
            default:
                return new CheckResult
                {
                    Status = AccountStatus.Error,
                    StatusCode = statusCode,
                    Error = $"unexpected status {statusCode}",
                    Elapsed = elapsed,
                };
        }
    }

    private static DiscordProfile? ParseProfile(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            return new DiscordProfile
            {
                Id = root.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "",
                Username = root.TryGetProperty("username", out var name) ? name.GetString() ?? "" : "",
                Avatar = root.TryGetProperty("avatar", out var avatar) ? avatar.GetString() : null,
                Email = root.TryGetProperty("email", out var email) ? email.GetString() : null,
                Phone = root.TryGetProperty("phone", out var phone) ? phone.GetString() : null,
                MfaEnabled = root.TryGetProperty("mfa_enabled", out var mfa) && mfa.GetBoolean(),
                Verified = root.TryGetProperty("verified", out var verified) && verified.GetBoolean(),
                PremiumType = root.TryGetProperty("premium_type", out var premium) ? premium.GetInt32() : 0,
                Flags = root.TryGetProperty("flags", out var flags) ? flags.GetInt32() : 0,
                Locale = root.TryGetProperty("locale", out var locale) ? locale.GetString() : null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
