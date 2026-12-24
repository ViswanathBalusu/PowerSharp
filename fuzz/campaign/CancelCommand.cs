// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Campaign;

/// <summary>
/// The command <c>cancel</c> (T14.27.04, FR-IMG-704): cancels the slowest inputs of a target while they run and measures how long the target goes on.
/// </summary>
internal static class CancelCommand
{
    /// <summary>The name of the command.</summary>
    public const string Name = "cancel";

    /// <summary>The usage text of the command, for the help of the tool.</summary>
    public const string Usage = """
        Options of cancel:
          --target <name>      The target whose cancellation is measured (repeatable). Required.
          --corpus <dir>       The folder of the evolved corpora of campaign, whose inputs are measured with the seeds.
          --slowest <n>        Cancel this many inputs, those that run the longest. Default: 16.
          --milliseconds <n>   The longest that a target may go on after the cancellation. Default: 100 (FR-IMG-704).
        Each input is cancelled early, in the middle and late in its run. An input that is too quick to be cancelled is not counted. A time
        over the limit is measured twice again, and the shortest counts, because the computer may have done something else.
        Exit codes: 0 every target stopped in time, 1 one did not, 2 usage errors.
        """;

    private const int Attempts = 3;

    // An input that ends sooner says nothing about cancellation.
    private static readonly TimeSpan s_quickest = TimeSpan.FromMilliseconds(5);

    private static readonly Oracle s_oracle = new();

    private static readonly double[] s_moments = [0.1, 0.5, 0.9];

    /// <summary>Runs <c>cancel</c>.</summary>
    /// <param name="args">The arguments, command first.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="registry">The targets.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, TargetRegistry registry)
    {
        List<IFuzzTarget> targets = [];
        string? corpus = null;
        int slowest = 16;
        int milliseconds = 100;
        for (int i = 1; i < args.Count; i += 2)
        {
            if (i + 1 >= args.Count)
            {
                return Fail(error, $"{args[i]} needs a value.");
            }

            string value = args[i + 1];
            bool valid = true;
            switch (args[i])
            {
                case "--target":
                    valid = registry.TryGet(value, out IFuzzTarget? target);
                    if (valid)
                    {
                        targets.Add(target!);
                    }

                    break;
                case "--corpus":
                    corpus = value;
                    break;
                case "--slowest":
                    valid = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out slowest) && slowest > 0;
                    break;
                case "--milliseconds":
                    valid = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out milliseconds) && milliseconds > 0;
                    break;
                default:
                    return Fail(error, $"unknown option '{args[i]}'.");
            }

            if (!valid)
            {
                return Fail(error, $"{args[i]} has the invalid value '{value}'.");
            }
        }

        if (targets.Count == 0)
        {
            return Fail(error, "cancel needs at least one --target.");
        }

        bool passed = true;
        foreach (IFuzzTarget target in targets)
        {
            CancelResult result = Measure(target, corpus, slowest, TimeSpan.FromMilliseconds(milliseconds));
            output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{target.Name}: {result.Cancelled} runs of {result.Inputs} inputs cancelled, the longest went on for {result.Longest.TotalMilliseconds:F1} ms"));
            if (result.Cancelled == 0 && SlowInputs.Of(target.Name).Count > 0)
            {
                error.WriteLine($"PowerSharp.Fuzz: no slow input of {target.Name} was cancelled.");
                passed = false;
            }
            else if (result.Longest > TimeSpan.FromMilliseconds(milliseconds))
            {
                // The hash names the input; the input itself is not written.
                error.WriteLine($"PowerSharp.Fuzz: {target.Name} went on for longer than {milliseconds} ms after the cancellation of the input {result.LongestInput}.");
                passed = false;
            }
        }

        return passed ? Program.Success : Program.FindingsFound;
    }

    /// <summary>Cancels the slowest inputs of a target.</summary>
    /// <param name="target">The target.</param>
    /// <param name="corpus">The folder of the evolved corpora, or <see langword="null"/>.</param>
    /// <param name="slowest">The most inputs.</param>
    /// <param name="limit">The time over which a measurement is made again.</param>
    /// <returns>The result.</returns>
    internal static CancelResult Measure(IFuzzTarget target, string? corpus, int slowest, TimeSpan limit)
    {
        IEnumerable<ReadOnlyMemory<byte>> all = [.. target.Seeds, .. SlowInputs.Of(target.Name)];
        if (corpus is not null)
        {
            all = all.Concat(CampaignCorpus.Restore(corpus, target.Name).Inputs);
        }

        (ReadOnlyMemory<byte> Input, TimeSpan Time)[] inputs =
        [
            .. all.Select(input => (Input: input, Time: Time(target, input))).Where(static input => input.Time >= s_quickest)
                .OrderByDescending(static input => input.Time).Take(slowest),
        ];
        int cancelled = 0;
        TimeSpan longest = TimeSpan.Zero;
        string longestInput = "";
        foreach ((ReadOnlyMemory<byte> input, TimeSpan time) in inputs)
        {
            foreach (double moment in s_moments)
            {
                TimeSpan? shortest = null;
                for (int attempt = 0; attempt < Attempts && (shortest is null || shortest > limit); attempt++)
                {
                    TimeSpan? latency = Cancel(target, input, time * moment);
                    shortest = latency < shortest ? latency : shortest ?? latency;
                }

                if (shortest is { } measured)
                {
                    cancelled++;
                    if (measured > longest)
                    {
                        longest = measured;
                        longestInput = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(input.Span))[..16];
                    }
                }
            }
        }

        return new CancelResult(inputs.Length, cancelled, longest, longestInput);
    }

    // The second run, because the first one compiles.
    private static TimeSpan Time(IFuzzTarget target, ReadOnlyMemory<byte> input)
    {
        _ = RunOnce(target, input, CancellationToken.None);
        long start = Stopwatch.GetTimestamp();
        _ = RunOnce(target, input, CancellationToken.None);
        return Stopwatch.GetElapsedTime(start);
    }

    // The time from the cancellation to the end of the run, or null when the run was not cancelled.
    private static TimeSpan? Cancel(IFuzzTarget target, ReadOnlyMemory<byte> input, TimeSpan after)
    {
        using var source = new CancellationTokenSource();
        using var started = new ManualResetEventSlim();
        bool wasCancelled = false;
        long end = 0;
        CancellationToken token = source.Token;
        var thread = new Thread(() =>
        {
            started.Set();
            wasCancelled = RunOnce(target, input, token);
            end = Stopwatch.GetTimestamp();
        });
        thread.Start();
        started.Wait(CancellationToken.None);
        long start = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(start) < after)
        {
            Thread.SpinWait(50);
        }

        long cancelledAt = Stopwatch.GetTimestamp();
        source.Cancel();
        thread.Join();
        return wasCancelled ? Stopwatch.GetElapsedTime(cancelledAt, end) : null;
    }

    // Whether the run ended with the cancellation. The other failures are the business of the campaign.
    private static bool RunOnce(IFuzzTarget target, ReadOnlyMemory<byte> input, CancellationToken cancellation)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: cancellation);
        try
        {
            _ = target.Run(input.Span, scope);
            return false;
        }
        catch (OperationCanceledException)
        {
            return true;
        }
        catch (Exception exception) when (s_oracle.IsAccepted(exception))
        {
            return false;
        }
    }

    private static int Fail(TextWriter error, string message)
    {
        error.WriteLine("PowerSharp.Fuzz: " + message);
        return Program.UsageError;
    }
}

/// <summary>What the cancellations of a target took.</summary>
/// <param name="Inputs">The inputs that run long enough.</param>
/// <param name="Cancelled">The runs that ended with the cancellation.</param>
/// <param name="Longest">The longest time from a cancellation to the end of the run.</param>
/// <param name="LongestInput">The start of the SHA-256 of its input.</param>
internal sealed record CancelResult(int Inputs, int Cancelled, TimeSpan Longest, string LongestInput);
