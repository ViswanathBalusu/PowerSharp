// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Conversion;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Robustness;

/// <summary>
/// Runs a deck through the library as a service does: load, describe, lint, save in every format. What throws is judged by the list of documented exceptions (spec 01 section 10).
/// </summary>
internal static class DeckExercise
{
    /// <summary>The edge of the pictures: the scene is built in full, and few pixels are painted.</summary>
    private const int LongEdge = 160;

    /// <summary>Gets every format.</summary>
    internal static readonly ExportFormat[] EveryFormat = Enum.GetValues<ExportFormat>();

    /// <summary>Gets the formats of a short run: each reader and writer once, and one picture format, which builds the scene.</summary>
    internal static readonly ExportFormat[] ShortFormats = [ExportFormat.Pptx, ExportFormat.Ppt, ExportFormat.Odp, ExportFormat.Pdf, ExportFormat.Html, ExportFormat.Markdown];

    /// <summary>Tells whether a load may end with an exception (spec 01 section 10). Cancellation is not among them: nobody cancels here.</summary>
    internal static bool IsDocumentedLoadFailure(Exception exception)
    {
        return exception is UnsupportedFormatException or CorruptDocumentException or EncryptedDocumentException or InvalidPasswordException or ResourceLimitExceededException or FeatureNotSupportedException
            || exception.GetType() == typeof(PowerSharpException);
    }

    /// <summary>Gets one line with the type of an exception and the first frames of the library.</summary>
    /// <param name="exception">The exception.</param>
    /// <param name="withMessage">Whether the message is in the line. It can have content of the document, so it is left out for a deck of the corpus.</param>
    internal static string Summary(Exception exception, bool withMessage = false)
    {
        var text = new StringBuilder(exception.GetType().Name);
        if (exception is PowerSharpException { Code: var code })
        {
            _ = text.Append(' ').Append(code);
        }

        if (withMessage)
        {
            _ = text.Append(" '").Append(exception.Message.ReplaceLineEndings(" ")).Append('\'');
        }

        string[] frames = [.. (exception.StackTrace ?? string.Empty).Split('\n').Select(static line => line.Trim()).Where(static line => line.Contains("PowerSharp.", StringComparison.Ordinal)).Take(4)];
        foreach (string frame in frames)
        {
            int end = frame.IndexOf(" in ", StringComparison.Ordinal);
            _ = text.Append(" < ").Append(end < 0 ? frame : frame[..end]);
        }

        return exception.InnerException is { } inner ? text.Append(" (inner ").Append(Summary(inner, withMessage)).Append(')').ToString() : text.ToString();
    }

    /// <summary>Loads a deck and uses it. Every undocumented exception is a line of the result; none stops the other steps.</summary>
    /// <param name="data">The file.</param>
    /// <param name="load">The options of the load.</param>
    /// <param name="formats">The formats to save.</param>
    /// <param name="mayFail">Whether documented failures are accepted, as for a damaged file.</param>
    /// <param name="loaded">Whether the file was loaded.</param>
    internal static List<string> Run(ReadOnlyMemory<byte> data, LoadOptions load, IReadOnlyList<ExportFormat> formats, bool mayFail, out bool loaded)
    {
        List<string> findings = [];
        Presentation? presentation = null;
        Step(findings, "load", mayFail, IsDocumentedLoadFailure, () => presentation = Presentation.Load(data, load));
        loaded = presentation is not null;
        if (presentation is null)
        {
            return findings;
        }

        using (presentation)
        {
            bool Documented(Exception exception)
            {
                return IsDocumented(exception, presentation);
            }

            Step(findings, "describe", mayFail, Documented, () => _ = presentation.Describe(new DescribeOptions(DetailLevel.Full)).ToJson());
            Step(findings, "lint", mayFail, Documented, () => _ = new DeckLinter().Lint(presentation));
            foreach (ExportFormat format in formats)
            {
                if (format is ExportFormat.Fodp or ExportFormat.PptxFlatXml && presentation.Security.HasPassword)
                {
                    // A flat file cannot be encrypted, so the writer has to refuse a deck that keeps its password.
                    Step(findings, format + " with a password", mayFail, Documented, () => _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => Save(presentation, format)));
                    continue;
                }

                Step(findings, format.ToString(), mayFail, Documented, () => Save(presentation, format));
            }
        }

        return findings;
    }

    /// <summary>Saves a deck in a format, every slide of it, without keeping the bytes.</summary>
    internal static void Save(Presentation presentation, ExportFormat format)
    {
        ConvertOptions options = Options();
        if (format is ExportFormat.Markdown or ExportFormat.Xaml)
        {
            // These write pictures or pages beside their first file, so a stream is not enough.
            using var folder = new TestTempDirectory();
            _ = Converter.Convert(presentation, folder.GetPath("deck" + ExportFormats.GetDefaultExtension(format)), options with { Format = format });
            return;
        }

        if (ExportFormats.GetKind(format) != ExportFormatKind.PerSlide)
        {
            using var output = new MemoryStream();
            _ = Converter.Convert(presentation, output, format, options);
            return;
        }

        // A deck without slides, or with hidden ones only, has no picture.
        for (int slide = 1; slide <= presentation.Slides.Count; slide++)
        {
            using var output = new MemoryStream();
            _ = Converter.Convert(presentation, output, format, options with { Slides = SlideSelection.Numbers(slide), IncludeHidden = true });
        }
    }

    /// <summary>Gets options that draw small pictures with fonts of the tests and a clock that stands still.</summary>
    internal static ConvertOptions Options()
    {
        var render = new RenderOptions { Fonts = DeterminismFonts.Options, Time = new TestClock() };
        return new ConvertOptions { Rendering = render, Raster = new RasterOptions { MaxLongEdge = LongEdge }, IncludeHidden = true };
    }

    /// <summary>Joins findings for a message, at most so many that the message can be read.</summary>
    internal static string Join(IReadOnlyCollection<string> findings)
    {
        const int Shown = 40;
        string more = findings.Count > Shown ? string.Create(CultureInfo.InvariantCulture, $"\n... and {findings.Count - Shown} more") : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"{findings.Count} finding(s):\n") + string.Join('\n', findings.Take(Shown)) + more;
    }

    // A damaged file can lose its slides or its masters. Saving documents that it throws then.
    private static bool IsDocumented(Exception exception, Presentation presentation)
    {
        return exception is PowerSharpException
            || (exception is InvalidOperationException
                && (presentation.Slides.Count == 0 || presentation.Masters.Count == 0 || presentation.Masters.Any(static master => master.Layouts.Count == 0) || presentation.Slides.Any(static slide => slide.Layout is null)));
    }

    private static void Step(List<string> findings, string name, bool mayFail, Func<Exception, bool> documented, Action action)
    {
        try
        {
            action();
        }
#pragma warning disable CA1031 // The audit looks for exceptions of every type.
        catch (Exception exception) when (!mayFail || !documented(exception))
#pragma warning restore CA1031
        {
            findings.Add(name + ": " + Summary(exception, withMessage: mayFail));
        }
#pragma warning disable CA1031 // What gets here is documented.
        catch (Exception)
#pragma warning restore CA1031
        {
            // A documented failure of a damaged file.
        }
    }
}
