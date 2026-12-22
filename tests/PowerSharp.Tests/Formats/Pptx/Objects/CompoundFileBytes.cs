// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Tests.Formats.Pptx.Objects;

/// <summary>Small valid compound files for the objects of the tests.</summary>
internal static class CompoundFileBytes
{
    public static byte[] WithStream(params byte[] content)
    {
        using var file = CompoundFile.Create();
        file.Root.AddStream("Data").SetContent(content);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Callback(static _ => DiagnosticAction.Continue)));
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }
}
