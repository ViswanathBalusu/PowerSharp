// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Conversion.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;

namespace PowerSharp.Conversion;

/// <summary>Brings a source of a merge to the slide size of the result (spec 34 section 6.3 step 3, FR-LOW-042).</summary>
/// <remarks>
/// The whole source is scaled before the import, by the rules of spec 07 section 6.4, so that its masters and layouts are scaled with its slides and equal masters of two sources are
/// still equal afterwards.
/// </remarks>
internal static class MergeScaler
{
    /// <summary>Gets whether a source has to be scaled.</summary>
    public static bool IsNeeded(Presentation source, SlideSize target, SlideSizeScaling scaling)
    {
        SlideSize size = source.SlideSize;
        return scaling != SlideSizeScaling.DoNotScale && (size.Width != target.Width || size.Height != target.Height);
    }

    /// <summary>Scales a source that belongs to the merge, and reports PS3404.</summary>
    /// <param name="source">The source, which is changed.</param>
    /// <param name="target">The size of the slides of the result.</param>
    /// <param name="scaling">How the content is scaled.</param>
    /// <param name="name">The name of the source.</param>
    /// <param name="sink">Receives the diagnostic.</param>
    public static void Scale(Presentation source, SlideSize target, SlideSizeScaling scaling, string name, IDiagnosticsSink sink)
    {
        source.SetSlideSize(target, scaling);
        new DiagnosticsReporter(sink).Report(DiagnosticDescriptors.MergeScaled, new DiagnosticLocation(PartName: name));
    }

    /// <summary>Makes a copy of a presentation that the merge may change.</summary>
    public static Presentation Copy(Presentation presentation, CancellationToken ct)
    {
        // The file in memory holds everything that a merge can take.
        return InMemoryCopy.Of(presentation, new LayoutServices { FontEmbedding = RenderingLayoutServices.Default.FontEmbedding }, ct);
    }
}
