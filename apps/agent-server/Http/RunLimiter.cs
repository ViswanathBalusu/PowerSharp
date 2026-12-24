// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents;

namespace PowerSharp.AgentServer.Http;

/// <summary>What a principal has open at a time.</summary>
internal enum OpenKind
{
    Run,
    Stream,
    Upload,
    NewWorkspace,
}

/// <summary>
/// Counts what each principal does (FR-AGT-358): requests in a minute, and runs, event streams and uploads at a time. It also knows whether the server still takes runs
/// (FR-AGT-364). What it keeps of a principal goes when nothing is open and its minute is over, so the number of people who were ever here does not matter.
/// </summary>
internal sealed class RunLimiter(ServerOptions options, TimeProvider clock)
{
    private static readonly int s_kinds = Enum.GetValues<OpenKind>().Length;

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Account> _accounts = new(StringComparer.Ordinal);
    private long _lastSweep = clock.GetTimestamp();
    private int _runs;
    private TaskCompletionSource? _idle;

    /// <summary>Gets how many runs go on.</summary>
    internal int Runs
    {
        get
        {
            lock (_lock)
            {
                return _runs;
            }
        }
    }

    /// <summary>Gets a value indicating whether the server takes no more runs.</summary>
    internal bool IsStopping
    {
        get
        {
            lock (_lock)
            {
                return _idle is not null;
            }
        }
    }

    /// <summary>Gets how many principals the limiter knows.</summary>
    internal int AccountCount
    {
        get
        {
            lock (_lock)
            {
                return _accounts.Count;
            }
        }
    }

    /// <summary>Counts a request.</summary>
    /// <returns>Zero, or how long the principal has to wait when it has had all requests of the minute.</returns>
    internal TimeSpan TakeRequest(Principal principal)
    {
        lock (_lock)
        {
            Sweep();
            Account account = Find(principal);
            double perSecond = options.Limits.RequestsPerMinute / 60.0;
            account.Refill(clock, options.Limits.RequestsPerMinute, perSecond);
            if (account.Tokens >= 1)
            {
                account.Tokens--;
                return TimeSpan.Zero;
            }

            return TimeSpan.FromSeconds((1 - account.Tokens) / perSecond);
        }
    }

    /// <summary>Counts something that stays open, until the lease is disposed.</summary>
    /// <returns>The lease, or <see langword="null"/> when there are as many as may be.</returns>
    internal IDisposable? TryOpen(Principal principal, OpenKind kind)
    {
        lock (_lock)
        {
            Account account = Find(principal);
            int limit = kind switch
            {
                OpenKind.Run => options.Limits.RunsPerPrincipal,
                OpenKind.Stream => options.Limits.StreamsPerPrincipal,
                OpenKind.Upload => options.HostLimits.MaxConcurrentUploads,
                _ => int.MaxValue,
            };
            if (account.Open[(int)kind] >= limit || (kind == OpenKind.Run && (_idle is not null || _runs >= options.Limits.Runs)))
            {
                return null;
            }

            account.Open[(int)kind]++;
            if (kind == OpenKind.Run)
            {
                _runs++;
            }

            return new Lease(this, account, kind);
        }
    }

    /// <summary>Gets how many of a kind the principal has open.</summary>
    internal int CountOpen(Principal principal, OpenKind kind)
    {
        lock (_lock)
        {
            return _accounts.TryGetValue(principal.Id, out Account? account) ? account.Open[(int)kind] : 0;
        }
    }

    /// <summary>Takes no more runs.</summary>
    /// <returns>A task that ends when the last run has ended.</returns>
    internal Task StopRunsAsync()
    {
        lock (_lock)
        {
            _idle ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (_runs == 0)
            {
                _ = _idle.TrySetResult();
            }

            return _idle.Task;
        }
    }

    private void Close(Account account, OpenKind kind)
    {
        lock (_lock)
        {
            account.Open[(int)kind]--;
            if (kind == OpenKind.Run && --_runs == 0)
            {
                _ = _idle?.TrySetResult();
            }
        }
    }

    private Account Find(Principal principal)
    {
        if (!_accounts.TryGetValue(principal.Id, out Account? account))
        {
            account = new Account { Tokens = options.Limits.RequestsPerMinute, Since = clock.GetTimestamp() };
            _accounts.Add(principal.Id, account);
        }

        return account;
    }

    private void Sweep()
    {
        if (clock.GetElapsedTime(_lastSweep) < TimeSpan.FromMinutes(1))
        {
            return;
        }

        _lastSweep = clock.GetTimestamp();
        foreach ((string id, Account account) in _accounts)
        {
            // After a minute the account has all its requests again, so a new one is the same.
            if (clock.GetElapsedTime(account.Since) >= TimeSpan.FromMinutes(1) && account.Open.All(static count => count == 0))
            {
                _ = _accounts.Remove(id);
            }
        }
    }

    private sealed class Account
    {
        internal int[] Open { get; } = new int[s_kinds];

        internal double Tokens { get; set; }

        internal long Since { get; set; }

        internal void Refill(TimeProvider clock, int most, double perSecond)
        {
            long now = clock.GetTimestamp();
            Tokens = Math.Min(most, Tokens + (clock.GetElapsedTime(Since, now).TotalSeconds * perSecond));
            Since = now;
        }
    }

    private sealed class Lease(RunLimiter owner, Account account, OpenKind kind) : IDisposable
    {
        private int _isClosed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _isClosed, 1) == 0)
            {
                owner.Close(account, kind);
            }
        }
    }
}
