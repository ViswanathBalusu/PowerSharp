// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.RichText;

namespace PowerSharp.Import.Html;

/// <summary>One import: its options, its limits and its diagnostics, and the steps from the text of a document to the presentation.</summary>
internal sealed class HtmlImportRun
{
    private const string Unit = "document";

    private readonly OperationScope _scope;

    private HtmlImportRun(HtmlImportOptions options, OperationScope scope)
    {
        _scope = scope;
        Options = options;
        Diagnostics = new ImportDiagnosticAggregator(scope.Diagnostics, Unit);
        Guard = new LimitGuard(scope) { Aggregator = Diagnostics };
    }

    /// <summary>Gets the options of the content.</summary>
    internal HtmlImportOptions Options { get; }

    /// <summary>Gets the limits.</summary>
    internal HtmlImportLimits Limits => Options.Limits;

    /// <summary>Gets the guard of the limits.</summary>
    internal LimitGuard Guard { get; }

    /// <summary>Gets the diagnostics.</summary>
    internal ImportDiagnosticAggregator Diagnostics { get; }

    /// <summary>Imports a document into a text body (FR-IMP-380, FR-IMP-381).</summary>
    /// <param name="target">The text body.</param>
    /// <param name="options">The options, or <see langword="null"/>.</param>
    /// <param name="read">Reads the document.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The result.</returns>
    internal static HtmlImportResult IntoText(TextBody target, HtmlImportOptions? options, Func<HtmlImportRun, string> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        options ??= HtmlImportOptions.Default;
        options.Validate();
        using OperationScope scope = CreateScope(options, cancellationToken);
        return scope.Run(operation => IntoText(target, options, read, operation));
    }

    /// <summary>Imports a document into a text body as a part of another operation.</summary>
    /// <param name="target">The text body.</param>
    /// <param name="options">The options, whose diagnostics and progress are those of the scope.</param>
    /// <param name="read">Reads the document.</param>
    /// <param name="scope">The scope of the operation.</param>
    /// <returns>The result.</returns>
    internal static HtmlImportResult IntoText(TextBody target, HtmlImportOptions options, Func<HtmlImportRun, string> read, OperationScope scope)
    {
        Presentation presentation = target.Presentation ?? throw new InvalidOperationException("The text body is in no presentation. Add its shape to a slide first.");
        int count = target.Paragraphs.Count;
        if (options.Insert == HtmlInsertMode.InsertAt && (options.InsertAtParagraph < 0 || options.InsertAtParagraph > count))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.InsertAtParagraph, "InsertAtParagraph is not from 0 to the number of paragraphs.");
        }

        var run = new HtmlImportRun(options, scope);
        var fragment = ClipboardFragment.Read(read(run), run.Limits, run.Guard, run.Diagnostics);
        int index = options.Insert switch
        {
            HtmlInsertMode.Append => count,
            HtmlInsertMode.InsertAt => options.InsertAtParagraph,
            _ => 0,
        };
        EffectiveRunProperties around = target.Paragraphs[Math.Clamp(index - 1, 0, count - 1)].GetEffective().DefaultRun;
        var conversion = new HtmlConversion(fragment, options, (options.BaseFontSize ?? around.Size).ToPoints(), run.Guard, run.Diagnostics);
        List<HtmlBlock> blocks = BlockBuilder.Build(conversion, FlowTarget.Text);
        var mapper = new StyleMapper(conversion, around.Bold, around.Italic);
        Paragraph[] paragraphs = [.. blocks.Cast<HtmlTextBlock>().Select(block => mapper.Map(block))];
        ImportTransaction.Run(presentation, _ => Insert(target, paragraphs, options.Insert, index, run.Guard));
        return new HtmlImportResult(paragraphs, run.Report([new ImportedUnitReport(Unit, null, null, null, 0, 0, 0, 0, 0, null)]));
    }

    /// <summary>Imports a document as slides.</summary>
    /// <param name="target">The presentation.</param>
    /// <param name="options">The options, or <see langword="null"/>.</param>
    /// <param name="read">Reads the document.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The result.</returns>
    internal static HtmlSlidesImportResult IntoSlides(Presentation target, HtmlSlideImportOptions? options, Func<HtmlImportRun, string> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        options ??= HtmlSlideImportOptions.Default;
        options.Validate(target);
        using OperationScope scope = CreateScope(options.Content, cancellationToken);
        return scope.Run(operation => IntoSlides(target, options, read, operation));
    }

    /// <summary>Imports a document as slides as a part of another operation.</summary>
    /// <param name="target">The presentation.</param>
    /// <param name="options">The options, whose diagnostics and progress are those of the scope.</param>
    /// <param name="read">Reads the document.</param>
    /// <param name="scope">The scope of the operation.</param>
    /// <returns>The result.</returns>
    internal static HtmlSlidesImportResult IntoSlides(Presentation target, HtmlSlideImportOptions options, Func<HtmlImportRun, string> read, OperationScope scope)
    {
        var run = new HtmlImportRun(options.Content, scope);
        var fragment = ClipboardFragment.Read(read(run), run.Limits, run.Guard, run.Diagnostics);
        return ImportTransaction.Run(target, _ =>
        {
            SlideFlow flow = new(target, options, run);
            return flow.Import(fragment);
        });
    }

    /// <summary>Starts to report how many blocks of the document are on slides.</summary>
    /// <param name="total">The number of all.</param>
    /// <returns>What is told of each block.</returns>
    internal ProgressScope BeginProgress(int total)
    {
        return _scope.Progress.BeginPhase(ProgressPhase.Importing, 1, total, ProgressUnit.Items);
    }

    /// <summary>Makes the report and passes the diagnostics on.</summary>
    /// <param name="units">What was made.</param>
    /// <returns>The report.</returns>
    internal ImportReport Report(IReadOnlyList<ImportedUnitReport> units)
    {
        return new ImportReport(ImportSourceKind.Html, units, [], Diagnostics.Complete());
    }

    /// <summary>Tells whether a text body has nothing but one empty paragraph.</summary>
    /// <param name="body">The text body.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal static bool IsVacant(TextBody body)
    {
        return body.Paragraphs.Count == 1 && body.Paragraphs[0].Items.Count == 0;
    }

    private static OperationScope CreateScope(HtmlImportOptions options, CancellationToken cancellationToken)
    {
        return new OperationScope(ResourceLimits.Server, options.Diagnostics.CreateReporter(), options.Progress, cancellation: cancellationToken);
    }

    private static void Insert(TextBody target, Paragraph[] paragraphs, HtmlInsertMode mode, int index, LimitGuard guard)
    {
        int former = target.Paragraphs.Count;
        bool replaces = mode == HtmlInsertMode.Replace || (IsVacant(target) && paragraphs.Length > 0);
        if (replaces)
        {
            index = former;
        }

        foreach (Paragraph paragraph in paragraphs)
        {
            guard.Tick();
            _ = target.InsertParagraph(index++, paragraph);
        }

        if (!replaces)
        {
            return;
        }

        // A text body has at least one paragraph: without new ones the last one is emptied by its removal.
        for (int i = former - 1; i >= 0; i--)
        {
            target.RemoveParagraphAt(i);
        }
    }
}
