// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Threading;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Smoke.Browser;

/// <summary>Entry point of the browser-wasm smoke host (T02.05.06, FR-PLT-015).</summary>
internal static class Program
{
    /// <summary>The argument that adds the negative control: a step that starts a thread, as a library that ignored FR-PLT-012 would.</summary>
    private const string StartThreadFixtureArgument = "--fixture-start-thread";

    private static int Main(string[] args)
    {
        // Browser-wasm has an in-memory file system; the default temporary directory exists, the scenario's folder is made here.
        string temporaryDirectory = Path.Combine(Path.GetTempPath(), "powersharp-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryDirectory);
        BrowserSmokeHost host = new(temporaryDirectory);
        var shared = SmokeScenario.CreateDefault();
        List<SmokeStep> steps = [.. shared.Steps, NoThreadsStep.Create()];
        if (Array.IndexOf(args, StartThreadFixtureArgument) >= 0)
        {
            // The weekly job loads the page a second time with this argument and requires the run to FAIL (T02.05.06): it proves
            // that a library that starts a thread breaks the job, so a green run means something.
            steps.Add(new SmokeStep("fixture-start-thread", static _ => StartThread()));
        }

        SmokeScenario scenario = new(steps);
        return scenario.Run(host) ? 0 : 1;
    }

    /// <summary>Starts a thread and waits for it: throws <see cref="PlatformNotSupportedException" /> on a runtime without threads.</summary>
    private static void StartThread()
    {
#pragma warning disable CA1416 // Thread.Start is unsupported on browser; calling it on purpose is the whole point of this probe.
        Thread thread = new(static () => { });
        thread.Start();
        thread.Join();
#pragma warning restore CA1416
    }

    /// <summary>A host that writes every line to the browser console (Console.Out), which run-headless.mjs reads.</summary>
    private sealed class BrowserSmokeHost : ISmokeHost
    {
        public BrowserSmokeHost(string temporaryDirectory)
        {
            TemporaryDirectory = temporaryDirectory;
        }

        public string TemporaryDirectory { get; }

        public void WriteLine(string line)
        {
            Console.Out.WriteLine(line);
            Console.Out.Flush();
        }

        public Stream OpenAsset(string name)
        {
            Stream? stream = typeof(SmokeScenario).Assembly.GetManifestResourceStream(name);
            return stream ?? throw new FileNotFoundException($"Embedded smoke asset '{name}' does not exist.", name);
        }
    }

    /// <summary>
    /// Step <c>no-threads</c> (FR-PLT-012, FR-PLT-014): the runtime has no threads, and library parallelism falls back to sequential
    /// execution on the calling thread without a <see cref="PlatformNotSupportedException" />.
    /// </summary>
    private static class NoThreadsStep
    {
        private const int Degree = 8;
        private const int ItemCount = 32;

        internal static SmokeStep Create()
        {
            return new SmokeStep("no-threads", Run);
        }

        private static void Run(ISmokeHost host)
        {
            SmokeFailureException.ThrowUnless(OperatingSystem.IsBrowser(), "OperatingSystem.IsBrowser() is false: the step does not run in a browser.");

            // The negative control: this runtime really has no threads, so a library that started one would fail here.
            bool threadRefused = false;
            try
            {
                StartThread();
            }
            catch (PlatformNotSupportedException)
            {
                threadRefused = true;
            }

            SmokeFailureException.ThrowUnless(threadRefused, "Thread.Start() succeeded: WasmEnableThreads is not false, so this job does not prove the no-thread fallback.");

            SmokeFailureException.ThrowUnless(!ParallelismPolicy.IsParallelismSupported, "ParallelismPolicy.IsParallelismSupported is true on browser-wasm.");
            int effective = ParallelismPolicy.EffectiveDegree(Degree);
            SmokeFailureException.ThrowUnless(effective == 1, $"EffectiveDegree({Degree}) is {effective}, expected 1.");

            int mainThread = Environment.CurrentManagedThreadId;
            int[] items = new int[ItemCount];
            for (int i = 0; i < items.Length; i++)
            {
                items[i] = i;
            }

            int[] threadIds = new int[ItemCount];
            int[] order = new int[ItemCount];
            int calls = 0;
            ParallelismPolicy.ForEach(
                items,
                Degree,
                (item, index) =>
                {
                    threadIds[index] = Environment.CurrentManagedThreadId;
                    order[index] = calls++;
                    SmokeFailureException.ThrowUnless(item == index, $"Callback {index} received item {item}.");
                },
                CancellationToken.None);

            SmokeFailureException.ThrowUnless(calls == ItemCount, $"{calls} of {ItemCount} callbacks ran.");
            for (int i = 0; i < ItemCount; i++)
            {
                SmokeFailureException.ThrowUnless(threadIds[i] == mainThread, $"Callback {i} ran on thread {threadIds[i]}, not on the main thread {mainThread}.");
                SmokeFailureException.ThrowUnless(order[i] == i, $"Callback {i} ran as number {order[i]}: sequential mode must run in index order.");
            }
        }
    }
}
