// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats;
using PowerSharp.SmartArt;

namespace PowerSharp.Tests.Agent.Operations.SmartArt;

/// <summary>A layout service that gives an empty drawing: the operations are tested here, the layout with the rendering package.</summary>
internal sealed class FakeLayoutService : ISmartArtLayoutService
{
    public static ApplyOptions Options { get; } = ApplyOptions.Default with { Layout = new LayoutServices { SmartArt = new FakeLayoutService() } };

    public SmartArtLayoutResult Layout(SmartArtFrame frame, SmartArtLayoutRequest request, CancellationToken ct)
    {
        return new SmartArtLayoutResult(new SmartArtDrawing([]), [], []);
    }
}
