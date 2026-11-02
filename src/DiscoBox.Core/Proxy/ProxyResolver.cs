using DiscoBox.Core.Logging;
using DiscoBox.Core.Models;
using DiscoBox.Core.Net;

namespace DiscoBox.Core.Proxy;

public class ResolvedProxy
{
    public ProxyEndpoint Endpoint { get; init; } = null!;

    public string? PoolLineId { get; init; }

    public string Description => Endpoint.MaskedUrl;
}

public class ProxyResolver
{
    public const int MaxRetakes = 3;

    public const int SessionLifetimeMinutes = 1440;

    private readonly ProxyPool pool;
    private readonly FileLogger logger;

    public ProxyResolver(ProxyPool pool, FileLogger logger)
    {
        this.pool = pool;
        this.logger = logger;
    }

    public ResolvedProxy? Resolve(Account account)
    {
        if (account.ProxyMode == ProxyMode.Manual)
        {
            if (string.IsNullOrWhiteSpace(account.ProxyUrl))
            {
                logger.Warn("proxy", $"account {account.Username}: manual mode without url, falling back to pool");
                return TakeFromPool();
            }

            try
            {
                return new ResolvedProxy { Endpoint = ProxyEndpoint.Parse(account.ProxyUrl) };
            }
            catch (FormatException exception)
            {
                logger.Error("proxy", $"account {account.Username}: bad manual proxy url", exception);
                return null;
            }
        }

        return TakeFromPool();
    }

    public void ReportFailure(ResolvedProxy failed)
    {
        if (failed.PoolLineId is null)
        {
            logger.Warn("proxy", "manual proxy reported dead, nothing to re-roll");
            return;
        }

        var line = pool.Find(failed.PoolLineId);
        if (line is null)
        {
            return;
        }

        var streak = pool.BumpFailStreak(line.Id);
        if (line.SessionId is null)
        {
            pool.MarkDead(line.Id);
            logger.Warn("proxy", $"pool line {line.Id} marked dead: own session credentials, cannot re-roll");
            return;
        }

        if (streak >= MaxRetakes)
        {
            pool.MarkDead(line.Id);
            logger.Warn("proxy", $"pool line {line.Id} marked dead after {streak} consecutive transport failures");
            return;
        }

        pool.AssignSession(line.Id, NewSessionId());
        logger.Warn("proxy",
            $"pool line {line.Id}: transport failure {streak}/{MaxRetakes}, session re-rolled to a new node");
    }

    public void Release(ResolvedProxy? resolved)
    {
        if (resolved?.PoolLineId is not null)
        {
            pool.Release(resolved.PoolLineId);
        }
    }

    private ResolvedProxy? TakeFromPool()
    {
        // TODO pin sessions per account once Pinned mode grows, per-line is a stopgap
        var line = pool.TakeFree();
        if (line is null)
        {
            logger.Warn("proxy", "no free proxy lines left in pool");
            return null;
        }

        if (line.InUseCount > 1)
        {
            logger.Warn("proxy", $"pool line {line.Id} shared by {line.InUseCount} concurrent runs");
        }

        try
        {
            return new ResolvedProxy
            {
                Endpoint = EnsureStickySession(ProxyEndpoint.Parse(line.Url), line),
                PoolLineId = line.Id,
            };
        }
        catch (FormatException exception)
        {
            logger.Error("proxy", $"pool line {line.Id} has bad url", exception);
            pool.MarkDead(line.Id);
            return null;
        }
    }

    private ProxyEndpoint EnsureStickySession(ProxyEndpoint endpoint, ProxyLine line)
    {
        if (endpoint.User is null)
        {
            return endpoint;
        }

        var password = endpoint.Password ?? "";
        if (password.Contains("_session-", StringComparison.OrdinalIgnoreCase))
        {
            return endpoint;
        }

        var sessionId = line.SessionId;
        if (string.IsNullOrEmpty(sessionId))
        {
            sessionId = NewSessionId();
            pool.AssignSession(line.Id, sessionId);
            logger.Info("proxy", $"pool line {line.Id}: assigned sticky session {sessionId}");
        }

        var suffix = password.Contains("_lifetime-", StringComparison.OrdinalIgnoreCase)
            ? $"_session-{sessionId}"
            : $"_session-{sessionId}_lifetime-{SessionLifetimeMinutes}";
        return new ProxyEndpoint
        {
            Scheme = endpoint.Scheme,
            Host = endpoint.Host,
            Port = endpoint.Port,
            User = endpoint.User,
            Password = password + suffix,
        };
    }

    private static string NewSessionId() => Guid.NewGuid().ToString("N")[..12];
}
