// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Smoke.Scenarios.Tests;

/// <summary>A host that keeps the lines of the steps.</summary>
internal sealed class RecordingHost(string temporaryDirectory) : ISmokeHost
{
    public List<string> Lines { get; } = [];

    public string TemporaryDirectory => temporaryDirectory;

    public void WriteLine(string line)
    {
        Lines.Add(line);
    }

    public Stream OpenAsset(string name)
    {
        return typeof(SmokeScenario).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException("No such asset.", name);
    }
}
