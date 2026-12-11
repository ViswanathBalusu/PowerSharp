// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// A backend for tests that declares configurable capabilities and records every call it receives: <see cref="IDisplayListBackend.BeginDocument"/>,
/// each page as the backend got it (after the planner rewrote it for the capabilities) and <see cref="IDisplayListBackend.EndDocument"/>
/// (spec 03 section 5, FR-DLS-078, T03.08.07).
/// </summary>
/// <remarks>
/// <para>
/// <b>What is recorded.</b> <see cref="Calls"/> is one line of text per call, in call order, for assertions on the sequence and on the page
/// content: <c>BeginDocument title="Q3" author=- language=en-US pages=2 structure=False</c>, <c>RenderPage 0 &lt;page text&gt;</c> and
/// <c>EndDocument</c>. The page text is made by the page formatter of the constructor; the default lists the page description, its size and
/// its opcodes, and a test passes the debug-text writer of S03.09 (<c>DisplayListTextWriter</c>) once it needs the full content. The
/// same calls with their arguments are in <see cref="Recorded"/>, the received pages in <see cref="Pages"/>. Reads of
/// <see cref="Capabilities"/> are counted in <see cref="CapabilityReads"/> and do not appear in <see cref="Calls"/>, so the capability
/// negotiation of a runner can be asserted without changing the expected call sequence.
/// </para>
/// <para>
/// <b>Behaviour.</b> The backend checks the call order that <see cref="IDisplayListBackend"/> allows it to enforce and throws
/// <see cref="InvalidOperationException"/> for a page outside a document and for a second <c>BeginDocument</c> before the first document
/// ended; it honours cancellation by throwing <see cref="OperationCanceledException"/> before it records a page. The hooks
/// <see cref="OnBeginDocument"/>, <see cref="OnRenderPage"/> and <see cref="OnEndDocument"/> run after the call was recorded, so a test can
/// cancel a token or throw from the backend at a chosen page. As a test double it keeps every page it received for as long as it lives.
/// </para>
/// <para>The class is not thread-safe: one document at a time, from one thread.</para>
/// </remarks>
public sealed class RecordingBackend : IDisplayListBackend
{
    /// <summary>Every <see cref="BackendCapabilities"/> flag that exists; the default of a recording backend, for which the planner rewrites nothing.</summary>
    public const BackendCapabilities AllCapabilities =
        BackendCapabilities.BlendModes | BackendCapabilities.SoftMasks | BackendCapabilities.Effects | BackendCapabilities.RectGradients
        | BackendCapabilities.ShapeGradients | BackendCapabilities.PatternPaint | BackendCapabilities.ImageTiling | BackendCapabilities.TextAsGlyphs
        | BackendCapabilities.Links | BackendCapabilities.StructureTags | BackendCapabilities.Isolation | BackendCapabilities.SweepGradients
        | BackendCapabilities.CompositeOperators;

    private readonly List<RecordedCall> _recorded = [];
    private readonly List<string> _calls = [];
    private readonly List<DisplayList> _pages = [];
    private readonly Func<DisplayList, string> _pageFormatter;
    private BackendCapabilities _capabilities;
    private int _capabilityReads;
    private bool _documentOpen;

    /// <summary>Creates a recording backend.</summary>
    /// <param name="capabilities">The capabilities to declare, or <see langword="null"/> for <see cref="AllCapabilities"/>.</param>
    /// <param name="pageFormatter">Writes the text recorded for a page after its index, or <see langword="null"/> for the opcode list of <see cref="DescribePage"/>.</param>
    public RecordingBackend(BackendCapabilities? capabilities = null, Func<DisplayList, string>? pageFormatter = null)
    {
        _capabilities = capabilities ?? AllCapabilities;
        _pageFormatter = pageFormatter ?? DescribePage;
    }

    /// <summary>Gets or sets the capabilities that the backend declares; each read is counted in <see cref="CapabilityReads"/>.</summary>
    /// <exception cref="InvalidOperationException">The value is set while a document is open: the capabilities do not change during a document.</exception>
    public BackendCapabilities Capabilities
    {
        get
        {
            _capabilityReads++;
            return _capabilities;
        }

        set
        {
            if (_documentOpen)
            {
                throw new InvalidOperationException("The capabilities of a backend do not change while a document is being rendered.");
            }

            _capabilities = value;
        }
    }

    /// <summary>Gets how many times <see cref="Capabilities"/> was read.</summary>
    public int CapabilityReads => _capabilityReads;

    /// <summary>Gets one line of text per call in call order; see the remarks of the class for the format.</summary>
    public IReadOnlyList<string> Calls => _calls;

    /// <summary>Gets the calls with their arguments, in call order.</summary>
    public IReadOnlyList<RecordedCall> Recorded => _recorded;

    /// <summary>Gets the pages that <see cref="IDisplayListBackend.RenderPage"/> received, in call order.</summary>
    public IReadOnlyList<DisplayList> Pages => _pages;

    /// <summary>Gets the description of the most recent document, or <see langword="null"/> before the first <c>BeginDocument</c>.</summary>
    public DocumentInfo? Info { get; private set; }

    /// <summary>Gets a value that tells whether a document is open: begun and not yet ended.</summary>
    public bool IsDocumentOpen => _documentOpen;

    /// <summary>Gets the number of documents that were ended.</summary>
    public int EndedDocumentCount { get; private set; }

    /// <summary>Gets or sets an action that runs at the end of <see cref="BeginDocument"/>, after the call was recorded.</summary>
    public Action<DocumentInfo>? OnBeginDocument { get; set; }

    /// <summary>Gets or sets an action that runs at the end of <see cref="RenderPage"/> with the page and the token, after the call was recorded.</summary>
    public Action<DisplayList, CancellationToken>? OnRenderPage { get; set; }

    /// <summary>Gets or sets an action that runs at the end of <see cref="EndDocument"/>, after the call was recorded.</summary>
    public Action? OnEndDocument { get; set; }

    /// <summary>Gets the calls as one text with a line feed after every line, for a snapshot or one string comparison.</summary>
    /// <returns>The lines of <see cref="Calls"/>, each ended by a line feed.</returns>
    public string GetCallsText()
    {
        var text = new StringBuilder();
        foreach (string call in _calls)
        {
            text.Append(call).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>Forgets every recorded call, page and counter; the capabilities and hooks stay.</summary>
    /// <exception cref="InvalidOperationException">A document is open.</exception>
    public void Clear()
    {
        if (_documentOpen)
        {
            throw new InvalidOperationException("A document is open; end it before the recording is cleared.");
        }

        _recorded.Clear();
        _calls.Clear();
        _pages.Clear();
        _capabilityReads = 0;
        EndedDocumentCount = 0;
        Info = null;
    }

    /// <summary>Describes a page for <see cref="Calls"/> by its description, its size and the opcodes of its commands, in one line.</summary>
    /// <param name="page">The page.</param>
    /// <returns>For example <c>Slide 0 "Slide 1": 960 x 540 pt, 3 commands: PushLayer FillPath PopLayer</c>; an empty page has no list after the colon.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public static string DescribePage(DisplayList page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var text = new StringBuilder(page.ToString());
        ReadOnlySpan<Command> commands = page.Commands;
        if (commands.Length != 0)
        {
            text.Append(':');
            foreach (Command command in commands)
            {
                text.Append(' ').Append(command.Opcode.ToString());
            }
        }

        return text.ToString();
    }

    /// <inheritdoc />
    public void BeginDocument(DocumentInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (_documentOpen)
        {
            throw new InvalidOperationException("BeginDocument was called before the previous document ended.");
        }

        _documentOpen = true;
        Info = info;
        string line = string.Create(
            CultureInfo.InvariantCulture,
            $"BeginDocument title={Quote(info.Title)} author={Quote(info.Author)} language={info.Language ?? "-"} pages={(info.PageCountHint is { } hint ? hint.ToString(CultureInfo.InvariantCulture) : "-")} structure={info.StructureTreeWanted}");
        Record(new RecordedCall(RecordedCallKind.BeginDocument, line, Info: info));
        OnBeginDocument?.Invoke(info);
    }

    /// <inheritdoc />
    public void RenderPage(DisplayList page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        ct.ThrowIfCancellationRequested();
        if (!_documentOpen)
        {
            throw new InvalidOperationException("RenderPage was called outside a document: BeginDocument has not been called, or the document ended.");
        }

        _pages.Add(page);
        string line = string.Create(CultureInfo.InvariantCulture, $"RenderPage {page.Info.Index} {_pageFormatter(page)}");
        Record(new RecordedCall(RecordedCallKind.RenderPage, line, Page: page, Token: ct));
        OnRenderPage?.Invoke(page, ct);
    }

    /// <inheritdoc />
    public void EndDocument()
    {
        if (!_documentOpen)
        {
            throw new InvalidOperationException("EndDocument was called without an open document.");
        }

        _documentOpen = false;
        EndedDocumentCount++;
        Record(new RecordedCall(RecordedCallKind.EndDocument, "EndDocument"));
        OnEndDocument?.Invoke();
    }

    private static string Quote(string? value)
    {
        return value is null ? "-" : string.Concat("\"", value, "\"");
    }

    private void Record(RecordedCall call)
    {
        _recorded.Add(call);
        _calls.Add(call.Text);
    }
}
