// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>A service that gives the same PNG for every shape and records what it was asked for.</summary>
internal sealed class FakeMathSnapshots(byte[] picture) : IMathSnapshotService
{
    /// <summary>A signature and header of a PNG that no other picture of the test decks has.</summary>
    public static byte[] Png { get; } =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 7, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0, 0, 0, 0,
    ];

    /// <summary>The names of the shapes, each with the resolution.</summary>
    public List<string> Requests { get; } = [];

    /// <summary>Save options with a service and a policy.</summary>
    public static PowerSharp.SaveOptions Options(MathFallbackPolicy? policy, FakeMathSnapshots? service = null, PowerSharp.Primitives.Diagnostics.IDiagnosticsSink? sink = null)
    {
        return new PowerSharp.SaveOptions
        {
            Pptx = new PptxSaveOptions { MathFallback = policy },
            Layout = new LayoutServices { MathSnapshot = service },
            Diagnostics = new PowerSharp.Primitives.Diagnostics.DiagnosticsOptions { Sink = sink ?? new PowerSharp.Testing.Diagnostics.RecordingDiagnosticsSink() },
        };
    }

    /// <inheritdoc/>
    public ReadOnlyMemory<byte> RenderPicture(Shape shape, int dotsPerInch, CancellationToken cancellationToken)
    {
        Requests.Add(shape.Name + "@" + dotsPerInch);
        return picture;
    }
}
