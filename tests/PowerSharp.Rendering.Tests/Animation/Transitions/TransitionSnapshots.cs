// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Animation;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>Snapshots of the frames between two plain pages, next to the tests.</summary>
internal static class TransitionSnapshots
{
    public static void AssertMatches(TransitionKind kind, TransitionOptions options, double progress, string name, [CallerFilePath] string testFile = "")
    {
        DisplayList frame = TransitionComposer.Compose(
            kind, options, progress, TransitionProbe.Plain(new ColorF(0, 0, 1, 1)), TransitionProbe.Plain(new ColorF(1, 0, 0, 1)), new TransitionComposeOptions { Seed = 1 });
        AssertMatches(frame, name, testFile);
    }

    public static void AssertMatches(DisplayList frame, string name, [CallerFilePath] string testFile = "")
    {
        string source = testFile.Replace('\\', '/');
        string folder = source[source.IndexOf("tests/PowerSharp.Rendering.Tests/", StringComparison.Ordinal)..source.LastIndexOf('/')];
        DisplayListSnapshot.AssertMatches(frame, RepositoryFiles.Path($"{folder}/Snapshots/{Path.GetFileNameWithoutExtension(source)}.{name}.dl.txt"));
    }
}
