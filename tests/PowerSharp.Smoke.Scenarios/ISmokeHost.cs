// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Smoke.Scenarios;

/// <summary>
/// What a smoke host (the NativeAOT console app, a platform smoke host or an in-process test) gives the
/// scenario: an output sink, access to embedded assets and a temporary directory (FR-PLT-060).
/// </summary>
public interface ISmokeHost
{
    /// <summary>Gets the directory a step may write temporary files to. It exists for the whole run.</summary>
    string TemporaryDirectory { get; }

    /// <summary>Writes one output line, without a line terminator in <paramref name="line" />.</summary>
    /// <param name="line">The line to write, for example <c>SMOKE assemblies PASS 3</c>.</param>
    void WriteLine(string line);

    /// <summary>Opens an asset that is embedded in the scenario library.</summary>
    /// <param name="name">The asset file name, for example <c>smoke.pptx</c>.</param>
    /// <returns>A readable stream. The caller disposes it.</returns>
    /// <exception cref="FileNotFoundException">No asset has that name.</exception>
    Stream OpenAsset(string name);
}
