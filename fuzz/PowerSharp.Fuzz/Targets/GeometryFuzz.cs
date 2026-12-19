// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Fuzz.Targets;

/// <summary>A size in EMU at which geometry is evaluated.</summary>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
internal readonly record struct FuzzSize(long Width, long Height);

/// <summary>An evaluation of geometry at one size, with the codes of the diagnostics it raised.</summary>
/// <param name="Geometry">The evaluated geometry.</param>
/// <param name="Codes">The codes of the diagnostics, in ordinal order, each once.</param>
/// <param name="Width">The width, in EMU.</param>
/// <param name="Height">The height, in EMU.</param>
internal sealed record FuzzEvaluation(EvaluatedGeometry Geometry, IReadOnlyList<string> Codes, long Width, long Height)
{
    /// <summary>Tells whether a diagnostic code was raised.</summary>
    /// <param name="code">The code, for example <c>PS0907</c>.</param>
    /// <returns><see langword="true"/> when it was.</returns>
    public bool Raised(string code)
    {
        return Codes.Contains(code, StringComparer.Ordinal);
    }
}

/// <summary>
/// The evaluation of geometry for the geometry targets (T09.17.04, FR-SHP-118 to FR-SHP-140, FR-SHP-303, FR-SHP-308): evaluates under the limits of the run, passes the diagnostics on to the run, and
/// writes what an evaluation produced as a text that two evaluations of the same geometry must share.
/// </summary>
internal static class GeometryFuzz
{
    /// <summary>The sizes in EMU that the targets evaluate at: a usual shape, a shape with no extent, and a shape with a large width.</summary>
    public static readonly FuzzSize[] Sizes = [new(914400, 457200), new(0, 0), new(1L << 40, 3)];

    /// <summary>The code of invalid geometry.</summary>
    public const string InvalidGeometry = "PS0907";

    /// <summary>The code of a path dropped because a coordinate is not finite.</summary>
    public const string NonFinite = "PS0910";

    /// <summary>Evaluates geometry at a size and keeps the codes that the evaluation reported; the codes are also given to the diagnostics of the run, so that they take part in the behaviour signature.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="size">The size.</param>
    /// <param name="scope">The scope of the run, whose limits the evaluation observes.</param>
    /// <returns>The evaluation.</returns>
    public static FuzzEvaluation Evaluate(ShapeGeometry geometry, FuzzSize size, OperationScope scope)
    {
        // The sink of the run discards what it is given, and a reporter that has no sink to give a diagnostic to raises none, so the evaluation reports to a sink of its own.
        List<Diagnostic> raised = [];
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Callback(diagnostic =>
        {
            raised.Add(diagnostic);
            return DiagnosticAction.Continue;
        }))
        {
            EmitTelemetry = false,
        };
        EvaluatedGeometry evaluated = GeometryEvaluator.EvaluateGeometry(geometry, new Length(size.Width), new Length(size.Height), new GeometryEvaluationContext(reporter, limits: scope.Limits));
        _ = reporter.Complete();
        List<string> codes = [];
        foreach (Diagnostic diagnostic in raised)
        {
            if (!codes.Contains(diagnostic.Code.Value, StringComparer.Ordinal))
            {
                codes.Add(diagnostic.Code.Value);
            }

            scope.Diagnostics.Report(diagnostic);
        }
        codes.Sort(StringComparer.Ordinal);
        return new FuzzEvaluation(evaluated, codes, size.Width, size.Height);
    }

    /// <summary>Writes the paths, the bounds, the sites, the handles, the text rectangle and the guides of an evaluation as text; two evaluations of the same geometry at the same size give the same text.</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="guideNames">The names whose values the text includes.</param>
    /// <returns>The text.</returns>
    public static string Digest(FuzzEvaluation evaluation, IEnumerable<string> guideNames)
    {
        EvaluatedGeometry geometry = evaluation.Geometry;
        var text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"size {evaluation.Width} {evaluation.Height} codes {string.Join(',', evaluation.Codes)}\n");
        foreach (EvaluatedPath path in geometry.Paths)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"path {path.Fill} {path.Stroke} {path.ExtrusionOk}:");
            foreach (EvaluatedSegment segment in path.Segments)
            {
                _ = text.Append(' ').Append(segment.Kind).Append(' ');
                AppendAll(text, segment.X1, segment.Y1, segment.X2, segment.Y2, segment.X3, segment.Y3);
            }

            _ = text.Append('\n');
        }

        _ = text.Append("bounds ");
        AppendAll(text, geometry.PathBounds.Left, geometry.PathBounds.Top, geometry.PathBounds.Right, geometry.PathBounds.Bottom);
        _ = text.Append("\ntext ");
        AppendAll(text, geometry.TextRect.Left, geometry.TextRect.Top, geometry.TextRect.Right, geometry.TextRect.Bottom);
        foreach (EvaluatedConnectionSite site in geometry.ConnectionSites)
        {
            _ = text.Append("\nsite ");
            AppendAll(text, site.X, site.Y, site.Direction);
        }

        foreach (EvaluatedHandle handle in geometry.Handles)
        {
            _ = text.Append("\nhandle ").Append(handle.Kind).Append(' ');
            AppendAll(text, handle.X, handle.Y);
        }

        foreach (string name in guideNames)
        {
            _ = text.Append("\nguide ").Append(name).Append(' ');
            AppendAll(text, geometry.GetGuide(name));
        }

        return text.ToString();
    }

    /// <summary>Gets the number that a value contributes to a digest: its bits, with every NaN as one.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    public static string Bits(double value)
    {
        return double.IsNaN(value) ? "NaN" : BitConverter.DoubleToInt64Bits(value).ToString("X16", CultureInfo.InvariantCulture);
    }

    /// <summary>Tells whether every coordinate of every path of an evaluation is finite: the paths that were not were dropped (FR-SHP-139).</summary>
    /// <param name="geometry">The evaluated geometry.</param>
    /// <returns><see langword="true"/> when all coordinates are finite.</returns>
    public static bool PathsAreFinite(EvaluatedGeometry geometry)
    {
        foreach (EvaluatedPath path in geometry.Paths)
        {
            foreach (EvaluatedSegment segment in path.Segments)
            {
                if (!double.IsFinite(segment.X1) || !double.IsFinite(segment.Y1) || !double.IsFinite(segment.X2) || !double.IsFinite(segment.Y2) || !double.IsFinite(segment.X3) || !double.IsFinite(segment.Y3))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static void AppendAll(StringBuilder text, params ReadOnlySpan<double> values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            _ = text.Append(i == 0 ? string.Empty : " ").Append(Bits(values[i]));
        }
    }
}
