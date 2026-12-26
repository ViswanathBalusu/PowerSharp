// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using Foundation;
using Microsoft.Win32.SafeHandles;
using PowerSharp.Smoke.Scenarios;
using UIKit;

namespace PowerSharp.Smoke.Apple;

/// <summary>The app of the Apple smoke host (T02.05.05): it runs the scenario once and ends with exit code 0 or 1.</summary>
[Register("SmokeApp")]
public sealed class SmokeApp : UIApplicationDelegate
{
    /// <summary>The main thread of an app has more stack than the others; the thread of the scenario gets 8 MB.</summary>
    private const int StackSize = 8 * 1024 * 1024;

    /// <inheritdoc />
    public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
    {
        // Not on the main thread: the system ends an app that does not finish launching.
        Thread thread = new(Run, StackSize) { IsBackground = true, Name = "smoke" };
        thread.Start();
        return true;
    }

    private static void Main(string[] args)
    {
        UIApplication.Main(args, null, typeof(SmokeApp));
    }

    private static void Run()
    {
        string temporaryDirectory = Path.Combine(Path.GetTempPath(), "powersharp-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryDirectory);
        bool passed;
        using (OutputSmokeHost host = new(temporaryDirectory))
        {
            passed = SmokeScenario.CreateDefault().Run(host);
        }

        Environment.Exit(passed ? 0 : 1);
    }

    /// <summary>
    /// Writes to file descriptor 1, which <c>simctl launch --console</c> shows. <c>Console.Out</c> of these platforms goes to the system log, which puts the
    /// time and the process before each line.
    /// </summary>
    private sealed class OutputSmokeHost : ISmokeHost, IDisposable
    {
        private readonly FileStream _output = new(new SafeFileHandle(1, ownsHandle: false), FileAccess.Write, bufferSize: 0);

        public OutputSmokeHost(string temporaryDirectory)
        {
            TemporaryDirectory = temporaryDirectory;
        }

        public string TemporaryDirectory { get; }

        public void WriteLine(string line)
        {
            _output.Write(Encoding.UTF8.GetBytes(line + "\n"));
        }

        public Stream OpenAsset(string name)
        {
            Stream? stream = typeof(SmokeScenario).Assembly.GetManifestResourceStream(name);
            return stream ?? throw new FileNotFoundException($"Embedded smoke asset '{name}' does not exist.", name);
        }

        public void Dispose()
        {
            _output.Dispose();
        }
    }
}
