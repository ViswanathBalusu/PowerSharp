// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Spreadsheet;

namespace PowerSharp;

/// <summary>The kinds of embedded binary content that <see cref="LoadOptions.DropEmbeddedBinaries"/> discards (spec 07 FR-DOM-302).</summary>
internal enum EmbeddedBinaryKind
{
    /// <summary>The data of an embedded OLE object. The preview image of the object is kept.</summary>
    OleObject = 0,

    /// <summary>The persistence data of an ActiveX control.</summary>
    ActiveXControl = 1,

    /// <summary>The VBA project of the presentation.</summary>
    VbaProject = 2,
}

/// <summary>
/// What a format reader needs from <see cref="LoadOptions"/> while it loads one document, and what it collects for the end of the load
/// (spec 07 section 3.4, FR-DOM-302, FR-DOM-303).
/// </summary>
/// <remarks>
/// <para>
/// <b>Dropping embedded binaries.</b> A reader that meets OLE embedded data, ActiveX persistence data or a VBA project asks
/// <see cref="TryDrop"/>. When <see cref="DropEmbeddedBinaries"/> is set the call counts the item and answers <see langword="true"/>, and the
/// reader skips the payload (it keeps the preview image of an OLE object); otherwise it answers <see langword="false"/> and the reader
/// keeps the payload as a blob, as it always does. The loader calls <see cref="ReportDroppedBinaries"/> once, when the load ends: it
/// delivers one PS0716 with the counts, and nothing when nothing was dropped.
/// </para>
/// <para>
/// <b>Default language.</b> <see cref="DefaultTextLanguage"/> is the language of text that declares none; <see cref="EffectiveLanguage"/>
/// applies it to a declared language that may be missing. Text that does declare a language, and text that inherits one from the
/// document, keeps it.
/// </para>
/// <para>
/// The context is thread-safe: slide parts that are parsed in parallel (<see cref="LoadOptions.MaxDegreeOfParallelism"/>) count their
/// drops through the same context. A drop that happens after the summary was reported, which only a lazily parsed slide can cause
/// (<see cref="LoadOptions.DeferSlideParsing"/>), is still carried out and counted, and is not reported again.
/// </para>
/// </remarks>
internal sealed class LoadContext
{
    private const string DeduplicationKey = "embeddedBinariesDropped";

    private readonly long[] _dropped = new long[3];
    private int _reported;

    /// <summary>Initializes the context of one load.</summary>
    /// <param name="options">The validated load options of the load.</param>
    /// <param name="diagnostics">The reporter of the load.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="diagnostics"/> is <see langword="null"/>.</exception>
    internal LoadContext(LoadOptions options, DiagnosticsReporter diagnostics)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(diagnostics);
        Options = options;
        Diagnostics = diagnostics;
    }

    /// <summary>Gets the load options of the load.</summary>
    internal LoadOptions Options { get; }

    /// <summary>Gets the reporter of the load.</summary>
    internal DiagnosticsReporter Diagnostics { get; }

    /// <summary>
    /// Gets a value that tells whether the load discards OLE embedded data, ActiveX persistence data and the VBA project, and keeps the
    /// preview images of OLE objects (<see cref="LoadOptions.DropEmbeddedBinaries"/>).
    /// </summary>
    internal bool DropEmbeddedBinaries => Options.DropEmbeddedBinaries;

    /// <summary>
    /// Gets the language tag of text that declares none (<see cref="LoadOptions.DefaultTextLanguage"/>), or <see langword="null"/> when
    /// the language stays undeclared.
    /// </summary>
    internal string? DefaultTextLanguage => Options.DefaultTextLanguage;

    /// <summary>Gets the total number of binaries that were dropped so far, of every kind.</summary>
    internal long DroppedCount => Interlocked.Read(ref _dropped[0]) + Interlocked.Read(ref _dropped[1]) + Interlocked.Read(ref _dropped[2]);

    /// <summary>Gets the language of a piece of text: the language it declares, else <see cref="DefaultTextLanguage"/>.</summary>
    /// <param name="declared">The language that the text declares, or <see langword="null"/> or an empty string when it declares none.</param>
    /// <returns>The language tag, or <see langword="null"/> when the text declares none and there is no default.</returns>
    internal string? EffectiveLanguage(string? declared)
    {
        return string.IsNullOrEmpty(declared) ? DefaultTextLanguage : declared;
    }

    /// <summary>
    /// Asks whether a reader drops an embedded binary, and counts it when it does (<see cref="LoadOptions.DropEmbeddedBinaries"/>).
    /// </summary>
    /// <param name="kind">The kind of the binary.</param>
    /// <param name="count">How many items of the kind the reader is about to skip; at least 1.</param>
    /// <returns><see langword="true"/> when the reader must not load the payload; <see langword="false"/> when it keeps it.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="EmbeddedBinaryKind"/>, or <paramref name="count"/> is below 1.</exception>
    internal bool TryDrop(EmbeddedBinaryKind kind, int count = 1)
    {
        RequireDefined(kind);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        if (!DropEmbeddedBinaries)
        {
            return false;
        }

        Interlocked.Add(ref _dropped[(int)kind], count);
        return true;
    }

    /// <summary>Gets how many binaries of a kind were dropped so far.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The count; 0 while nothing was dropped.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="EmbeddedBinaryKind"/>.</exception>
    internal long GetDroppedCount(EmbeddedBinaryKind kind)
    {
        RequireDefined(kind);
        return Interlocked.Read(ref _dropped[(int)kind]);
    }

    /// <summary>
    /// Reports the counts of the dropped binaries as one PS0716 (info), when any were dropped; the first call reports and later calls do
    /// nothing (spec 07 FR-DOM-302).
    /// </summary>
    internal void ReportDroppedBinaries()
    {
        long ole = GetDroppedCount(EmbeddedBinaryKind.OleObject);
        long activeX = GetDroppedCount(EmbeddedBinaryKind.ActiveXControl);
        long vba = GetDroppedCount(EmbeddedBinaryKind.VbaProject);
        if (ole + activeX + vba == 0 || Interlocked.Exchange(ref _reported, 1) != 0)
        {
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.EmbeddedBinariesDropped;
        if (!Diagnostics.IsEnabled(descriptor))
        {
            return;
        }

        Diagnostics.Report(
            new Diagnostic
            {
                Code = descriptor.Code,
                Severity = descriptor.DefaultSeverity,
                Category = descriptor.Category,
                Message = BuildMessage(descriptor, ole, activeX, vba),
                Arguments =
                [
                    new KeyValuePair<string, string>("oleObjects", MessageText.Invariant(ole)),
                    new KeyValuePair<string, string>("activeXControls", MessageText.Invariant(activeX)),
                    new KeyValuePair<string, string>("vbaProjects", MessageText.Invariant(vba)),
                ],
            },
            DeduplicationKey);
    }

    /// <summary>
    /// Reports, as a PS3401 warning, the OLE objects and ActiveX controls that a loader keeps although <see cref="LoadOptions.DropEmbeddedBinaries"/> asks for their removal, so that nobody takes the
    /// presentation for free of them; nothing when the option is off or there are none.
    /// </summary>
    /// <param name="oleObjects">The number of OLE objects and embedded packages that are kept.</param>
    /// <param name="activeXControls">The number of ActiveX controls that are kept.</param>
    internal void ReportKeptBinaries(long oleObjects, long activeXControls)
    {
        if (!DropEmbeddedBinaries || oleObjects + activeXControls == 0)
        {
            return;
        }

        var builder = new StringBuilder("DropEmbeddedBinaries removed only the VBA project; still in the presentation: ");
        bool first = true;
        Append(builder, ref first, oleObjects, "OLE object", "OLE objects");
        Append(builder, ref first, activeXControls, "ActiveX control", "ActiveX controls");
        ReportIgnored(builder.Append('.').ToString(), nameof(LoadOptions.DropEmbeddedBinaries));
    }

    /// <summary>Reports, as one PS3401 warning, the options that were given but that nothing reads for the format yet (<see cref="LoadOptions"/>); nothing when there are none.</summary>
    internal void ReportOptionsWithoutEffect()
    {
        var names = new List<string>();
        if (DefaultTextLanguage is not null)
        {
            names.Add(nameof(LoadOptions.DefaultTextLanguage));
        }

        if (Options.Fonts != FontOptions.Default)
        {
            names.Add(nameof(LoadOptions.Fonts));
        }

        if (Options.Charts != ChartWorkbookOptions.Default)
        {
            names.Add(nameof(LoadOptions.Charts));
        }

        if (Options.Resources is not null)
        {
            names.Add(nameof(LoadOptions.Resources));
        }

        if (names.Count > 0)
        {
            ReportIgnored("These load options have no effect yet: " + string.Join(", ", names) + ".", string.Join(' ', names));
        }
    }

    private void ReportIgnored(string message, string options)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.OptionsIgnored;
        Diagnostics.Report(
            new Diagnostic
            {
                Code = descriptor.Code,
                Severity = DiagnosticSeverity.Warning,
                Category = descriptor.Category,
                Message = message,
                Arguments = [new KeyValuePair<string, string>("options", options)],
            },
            "LoadOptions:" + options);
    }

    private static string BuildMessage(DiagnosticDescriptor descriptor, long ole, long activeX, long vba)
    {
        // The registry text ends in "(counts in the message)."; the counts replace that remark.
        string template = descriptor.MessageTemplate.Template;
        int remark = template.IndexOf(" (counts", StringComparison.Ordinal);
        var builder = new StringBuilder(remark >= 0 ? template[..remark] : template.TrimEnd('.'));
        builder.Append(" (");
        bool first = true;
        Append(builder, ref first, ole, "OLE object", "OLE objects");
        Append(builder, ref first, activeX, "ActiveX control", "ActiveX controls");
        Append(builder, ref first, vba, "VBA project", "VBA projects");
        builder.Append(").");
        return builder.ToString();
    }

    private static void Append(StringBuilder builder, ref bool first, long count, string singular, string plural)
    {
        if (count == 0)
        {
            return;
        }

        if (!first)
        {
            builder.Append(", ");
        }

        first = false;
        builder.Append(MessageText.Invariant(count)).Append(' ').Append(count == 1 ? singular : plural);
    }

    private static void RequireDefined(EmbeddedBinaryKind kind)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The value is not a kind of embedded binary.");
        }
    }
}
