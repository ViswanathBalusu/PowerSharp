// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Android.App;
using Android.OS;
using Android.Util;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Smoke.Android;

/// <summary>The only activity of the Android smoke host (T02.05.04): it runs the scenario once and closes.</summary>
[Activity(Name = "org.powersharp.smoke.MainActivity", Label = "PowerSharp smoke", MainLauncher = true, Exported = true)]
public sealed class MainActivity : Activity
{
    /// <summary>The tag of the lines in the log of the device; eng/ci/android-smoke.sh reads this tag.</summary>
    private const string LogTag = "PowerSharp";

    /// <summary>The main thread of an app has 8 MB of stack; the thread of the scenario gets the same.</summary>
    private const int StackSize = 8 * 1024 * 1024;

    /// <inheritdoc />
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // Not on the main thread: Android ends an app that does not answer for some seconds.
        Thread thread = new(Run, StackSize) { IsBackground = true, Name = "smoke" };
        thread.Start();
    }

    private void Run()
    {
        string temporaryDirectory = Path.Combine(CacheDir!.AbsolutePath, "powersharp-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryDirectory);
        SmokeScenario.CreateDefault().Run(new LogSmokeHost(temporaryDirectory));
        RunOnUiThread(Finish);
    }

    private sealed class LogSmokeHost : ISmokeHost
    {
        public LogSmokeHost(string temporaryDirectory)
        {
            TemporaryDirectory = temporaryDirectory;
        }

        public string TemporaryDirectory { get; }

        public void WriteLine(string line)
        {
            Log.Info(LogTag, line);
        }

        public Stream OpenAsset(string name)
        {
            Stream? stream = typeof(SmokeScenario).Assembly.GetManifestResourceStream(name);
            return stream ?? throw new FileNotFoundException($"Embedded smoke asset '{name}' does not exist.", name);
        }
    }
}
