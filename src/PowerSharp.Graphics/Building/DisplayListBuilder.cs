// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

// The resource types of chapter 03 are defined by later stories. The builder closes the resource tables over the same types as
// DisplayList; when a task replaces an alias in DisplayList.cs it replaces the matching alias here (see the list there).
using PendingGlyphRun = object;
using PendingImage = object;
using PendingLink = object;
using PendingPaint = PowerSharp.Graphics.Paints.Paint;
using PendingPath = PowerSharp.Graphics.Paths.Path;
using PendingStroke = PowerSharp.Graphics.Paths.StrokeStyle;
using PendingSubList = object;
using PendingTag = object;

namespace PowerSharp.Graphics.Building;

/// <summary>
/// Records the commands of one page and finishes them as an immutable <see cref="DisplayList"/> (spec 03 section 4,
/// FR-DLS-010, FR-DLS-012).
/// </summary>
/// <remarks>
/// <para>
/// Scoped commands come in pairs: <see cref="PushTransform"/>/<see cref="PopTransform"/>, <see cref="PushClip"/> or
/// <see cref="PushClipGlyphs"/>/<see cref="PopClip"/>, <see cref="PushLayer"/>/<see cref="PopLayer"/>,
/// <see cref="BeginTag"/>/<see cref="EndTag"/>, <see cref="BeginArtifact"/>/<see cref="EndArtifact"/> and
/// <see cref="BeginElement"/>/<see cref="EndElement"/>. The builder keeps a stack of the open scopes: a closing method that does
/// not match the innermost open scope throws <see cref="InvalidOperationException"/> naming both scopes and records nothing, and
/// <see cref="Build"/> throws while any scope is open, listing the open scopes innermost first. Every opening method has a
/// counterpart (<see cref="Transform"/>, <see cref="Clip"/>, <see cref="ClipGlyphs"/>, <see cref="Layer"/>, <see cref="Tag"/>,
/// <see cref="Artifact"/>, <see cref="Element"/>) that returns a <see cref="BuilderScope"/> for a <c>using</c> statement, so a
/// scope cannot be forgotten:
/// </para>
/// <code>
/// using (builder.Transform(Matrix3x2.CreateTranslation(10f, 20f)))
/// using (builder.Layer(new LayerParams(0.5f)))
/// {
///     // commands drawn here are translated and composited at half opacity
/// }
/// </code>
/// <para>
/// <see cref="CurrentTransform"/> is the product of the transforms of the open transform scopes. A <see cref="PushTransform"/>
/// pre-multiplies it with the new matrix in the row-vector convention of spec 03 section 3 (<c>current' = matrix × current</c>),
/// so the new matrix applies to a point first, and <see cref="PopTransform"/> restores the previous value.
/// </para>
/// <para>
/// <see cref="Build"/> hands the recorded commands to a new <see cref="DisplayList"/> and resets the builder to an empty page of
/// the same size, background and description, so one builder can produce several pages and a finished list never changes.
/// Validation of arguments, resource IDs, interning, sub-lists, bounds and limits are added by the following stories of E03; until
/// then the resource tables of a built list are empty. A builder is not thread-safe.
/// </para>
/// </remarks>
public sealed class DisplayListBuilder
{
    private readonly List<Command> _commands = [];
    private readonly CommandPayloadWriter _payloads = new();
    private readonly ScopeStack _scopes = new();
    private Matrix3x2 _currentTransform = Matrix3x2.Identity;

    /// <summary>Creates a builder for a page.</summary>
    /// <param name="pageSize">The size of the page in points.</param>
    /// <param name="info">The description of the page; the default is the first slide with an empty label.</param>
    /// <param name="background">The color that fills the page before the first command, or <see langword="null"/> for a transparent page.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="pageSize"/> is NaN, infinite or negative, or <paramref name="background"/> has a NaN or infinite component.
    /// </exception>
    public DisplayListBuilder(SizeF pageSize, PageInfo info = default, ColorF? background = null)
    {
        if (!pageSize.IsFinite || pageSize.Width < 0f || pageSize.Height < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), pageSize, "The page size must be finite and not negative.");
        }

        if (background is { } color && !(float.IsFinite(color.R) && float.IsFinite(color.G) && float.IsFinite(color.B) && float.IsFinite(color.A)))
        {
            throw new ArgumentOutOfRangeException(nameof(background), color, "The background color has a NaN or infinite component.");
        }

        PageSize = pageSize;
        Info = info;
        Background = background;
    }

    /// <summary>Gets the size of the page in points.</summary>
    public SizeF PageSize { get; }

    /// <summary>Gets the description of the page.</summary>
    public PageInfo Info { get; }

    /// <summary>Gets the color that fills the page before the first command, or <see langword="null"/> for a transparent page.</summary>
    public ColorF? Background { get; }

    /// <summary>Gets the number of commands recorded since the builder was created or last built.</summary>
    public int CommandCount => _commands.Count;

    /// <summary>Gets the number of scopes that are open now.</summary>
    public int ScopeDepth => _scopes.Count;

    /// <summary>Gets the transform that maps the coordinates of the next drawing command to page space: the product of the open transform scopes.</summary>
    public Matrix3x2 CurrentTransform => _currentTransform;

    /// <summary>Pre-multiplies the current transform by a matrix and opens a transform scope.</summary>
    /// <param name="transform">The matrix in the row-vector convention; it applies to a point before the current transform does.</param>
    public void PushTransform(Matrix3x2 transform)
    {
        Command command = _payloads.PushTransform(transform);
        Matrix3x2 saved = _currentTransform;
        Open(command, saved);
        _currentTransform = Matrix3x2.Multiply(transform, saved);
    }

    /// <summary>Closes the innermost scope, which must be a <see cref="PushTransform"/> scope, and restores the previous transform.</summary>
    /// <exception cref="InvalidOperationException">The innermost open scope is not a transform scope, or no scope is open.</exception>
    public void PopTransform()
    {
        Close(Opcode.PopTransform, Command.PopTransform());
    }

    /// <summary>Intersects the clip with a path and opens a clip scope.</summary>
    /// <param name="path">The path whose interior clips.</param>
    /// <param name="fillRule">The rule that decides what is inside the path.</param>
    /// <param name="antialias"><see langword="true"/> to antialias the clip edge.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="path"/> has a negative index or <paramref name="fillRule"/> is not defined.</exception>
    public void PushClip(PathId path, FillRule fillRule = FillRule.NonZero, bool antialias = true)
    {
        Open(Command.PushClip(path, fillRule, antialias), default);
    }

    /// <summary>Intersects the clip with the outlines of a glyph run and opens a clip scope.</summary>
    /// <param name="glyphRun">The glyph run whose outlines clip.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphRun"/> has a negative index.</exception>
    public void PushClipGlyphs(GlyphRunId glyphRun)
    {
        Open(Command.PushClipGlyphs(glyphRun), default);
    }

    /// <summary>Closes the innermost scope, which must be a <see cref="PushClip"/> or <see cref="PushClipGlyphs"/> scope, and restores the previous clip.</summary>
    /// <exception cref="InvalidOperationException">The innermost open scope is not a clip scope, or no scope is open.</exception>
    public void PopClip()
    {
        Close(Opcode.PopClip, Command.PopClip());
    }

    /// <summary>Starts an offscreen group that is composited when the layer scope closes.</summary>
    /// <param name="parameters">The opacity, blend mode, isolation, clip, mask, effects and bounds hint of the group.</param>
    public void PushLayer(LayerParams parameters)
    {
        Open(_payloads.PushLayer(parameters), default);
    }

    /// <summary>Closes the innermost scope, which must be a <see cref="PushLayer"/> scope, and composites the group.</summary>
    /// <exception cref="InvalidOperationException">The innermost open scope is not a layer scope, or no scope is open.</exception>
    public void PopLayer()
    {
        Close(Opcode.PopLayer, Command.PopLayer());
    }

    /// <summary>Opens a logical structure element for PDF/UA and HTML.</summary>
    /// <param name="tag">The structure tag.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tag"/> has a negative index.</exception>
    public void BeginTag(TagId tag)
    {
        Open(Command.BeginTag(tag), default);
    }

    /// <summary>Closes the innermost scope, which must be a <see cref="BeginTag"/> scope.</summary>
    /// <exception cref="InvalidOperationException">The innermost open scope is not a tag scope, or no scope is open.</exception>
    public void EndTag()
    {
        Close(Opcode.EndTag, Command.EndTag());
    }

    /// <summary>Opens content that is not part of the logical structure.</summary>
    /// <param name="kind">The kind of artifact.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not defined.</exception>
    public void BeginArtifact(ArtifactKind kind)
    {
        Open(Command.BeginArtifact(kind), default);
    }

    /// <summary>Closes the innermost scope, which must be a <see cref="BeginArtifact"/> scope.</summary>
    /// <exception cref="InvalidOperationException">The innermost open scope is not an artifact scope, or no scope is open.</exception>
    public void EndArtifact()
    {
        Close(Opcode.EndArtifact, Command.EndArtifact());
    }

    /// <summary>Opens an element annotation that draws nothing and gives the commands inside it a canonical element ref.</summary>
    /// <param name="elementRef">The canonical element ref of spec 38 section 4 as text.</param>
    /// <exception cref="ArgumentNullException"><paramref name="elementRef"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="elementRef"/> is empty.</exception>
    public void BeginElement(string elementRef)
    {
        Open(_payloads.BeginElement(elementRef), default);
    }

    /// <summary>Closes the innermost scope, which must be a <see cref="BeginElement"/> scope.</summary>
    /// <exception cref="InvalidOperationException">The innermost open scope is not an element scope, or no scope is open.</exception>
    public void EndElement()
    {
        Close(Opcode.EndElement, Command.EndElement());
    }

    /// <summary>Opens a transform scope that closes when the returned value is disposed.</summary>
    /// <param name="transform">The matrix to pre-multiply; see <see cref="PushTransform"/>.</param>
    /// <returns>The scope to dispose, normally by a <c>using</c> statement.</returns>
    public BuilderScope Transform(Matrix3x2 transform)
    {
        PushTransform(transform);
        return NewScope(Opcode.PushTransform);
    }

    /// <summary>Opens a clip scope that closes when the returned value is disposed.</summary>
    /// <param name="path">The path whose interior clips.</param>
    /// <param name="fillRule">The rule that decides what is inside the path.</param>
    /// <param name="antialias"><see langword="true"/> to antialias the clip edge.</param>
    /// <returns>The scope to dispose, normally by a <c>using</c> statement.</returns>
    public BuilderScope Clip(PathId path, FillRule fillRule = FillRule.NonZero, bool antialias = true)
    {
        PushClip(path, fillRule, antialias);
        return NewScope(Opcode.PushClip);
    }

    /// <summary>Opens a glyph-clip scope that closes when the returned value is disposed.</summary>
    /// <param name="glyphRun">The glyph run whose outlines clip.</param>
    /// <returns>The scope to dispose, normally by a <c>using</c> statement.</returns>
    public BuilderScope ClipGlyphs(GlyphRunId glyphRun)
    {
        PushClipGlyphs(glyphRun);
        return NewScope(Opcode.PushClipGlyphs);
    }

    /// <summary>Opens a layer scope that closes when the returned value is disposed.</summary>
    /// <param name="parameters">The parameters of the group.</param>
    /// <returns>The scope to dispose, normally by a <c>using</c> statement.</returns>
    public BuilderScope Layer(LayerParams parameters)
    {
        PushLayer(parameters);
        return NewScope(Opcode.PushLayer);
    }

    /// <summary>Opens a structure-tag scope that closes when the returned value is disposed.</summary>
    /// <param name="tag">The structure tag.</param>
    /// <returns>The scope to dispose, normally by a <c>using</c> statement.</returns>
    public BuilderScope Tag(TagId tag)
    {
        BeginTag(tag);
        return NewScope(Opcode.BeginTag);
    }

    /// <summary>Opens an artifact scope that closes when the returned value is disposed.</summary>
    /// <param name="kind">The kind of artifact.</param>
    /// <returns>The scope to dispose, normally by a <c>using</c> statement.</returns>
    public BuilderScope Artifact(ArtifactKind kind)
    {
        BeginArtifact(kind);
        return NewScope(Opcode.BeginArtifact);
    }

    /// <summary>Opens an element-annotation scope that closes when the returned value is disposed.</summary>
    /// <param name="elementRef">The canonical element ref as text.</param>
    /// <returns>The scope to dispose, normally by a <c>using</c> statement.</returns>
    public BuilderScope Element(string elementRef)
    {
        BeginElement(elementRef);
        return NewScope(Opcode.BeginElement);
    }

    /// <summary>Finishes the page: freezes the recorded commands into a display list and resets the builder to an empty page.</summary>
    /// <returns>The immutable display list.</returns>
    /// <exception cref="InvalidOperationException">
    /// A scope is still open; the message lists the open scopes innermost first. The builder is unchanged, so the scopes can be closed
    /// and <see cref="Build"/> called again.
    /// </exception>
    public DisplayList Build()
    {
        if (_scopes.Count != 0)
        {
            throw new InvalidOperationException("The display list cannot be built: " + _scopes.DescribeOpenScopes());
        }

        var list = new DisplayList(
            PageSize,
            Background,
            Info,
            _commands.ToArray(),
            [],
            CreateEmptyResources(),
            _payloads.Build());
        _commands.Clear();
        _payloads.Clear();
        _currentTransform = Matrix3x2.Identity;
        return list;
    }

    // Called by BuilderScope.Dispose. depth is the number of open scopes right after the scope opened.
    internal void CloseScope(Opcode opening, int commandIndex, int depth)
    {
        if (_scopes.Count > depth)
        {
            ScopeStack.Entry inner = _scopes.Innermost;
            throw new InvalidOperationException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The scope opened by {opening} (command {commandIndex}) cannot be closed while {inner.Opening} (command {inner.CommandIndex}) is still open; close the inner scope first."));
        }

        if (_scopes.Count < depth || IsOtherScope(_scopes[depth - 1], opening, commandIndex))
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"The scope opened by {opening} (command {commandIndex}) is already closed."));
        }

        Opcode closing = ScopeStack.ClosingOpcodeOf(opening);
        Close(closing, closing switch
        {
            Opcode.PopTransform => Command.PopTransform(),
            Opcode.PopClip => Command.PopClip(),
            Opcode.PopLayer => Command.PopLayer(),
            Opcode.EndTag => Command.EndTag(),
            Opcode.EndArtifact => Command.EndArtifact(),
            _ => Command.EndElement(),
        });
    }

    private static bool IsOtherScope(ScopeStack.Entry entry, Opcode opening, int commandIndex)
    {
        return entry.Opening != opening || entry.CommandIndex != commandIndex;
    }

    private static DisplayListResources<PendingPath, PendingPaint, PendingStroke, PendingImage, PendingGlyphRun, PendingSubList, PendingLink, PendingTag> CreateEmptyResources()
    {
        return new DisplayListResources<PendingPath, PendingPaint, PendingStroke, PendingImage, PendingGlyphRun, PendingSubList, PendingLink, PendingTag>(
            ResourceTable.Empty<PathId, PendingPath>(),
            ResourceTable.Empty<PaintId, PendingPaint>(),
            ResourceTable.Empty<StrokeId, PendingStroke>(),
            ResourceTable.Empty<ImageId, PendingImage>(),
            ResourceTable.Empty<GlyphRunId, PendingGlyphRun>(),
            ResourceTable.Empty<SubListId, PendingSubList>(),
            ResourceTable.Empty<LinkId, PendingLink>(),
            ResourceTable.Empty<TagId, PendingTag>());
    }

    private BuilderScope NewScope(Opcode opening)
    {
        return new BuilderScope(this, opening, _commands.Count - 1, _scopes.Count);
    }

    private void Open(Command command, Matrix3x2 savedTransform)
    {
        _scopes.Push(command.Opcode, _commands.Count, savedTransform);
        _commands.Add(command);
    }

    private void Close(Opcode closing, Command command)
    {
        if (!_scopes.TryPop(closing, _commands.Count, out ScopeStack.Entry closed, out string? error))
        {
            throw new InvalidOperationException(error);
        }

        if (closed.Opening == Opcode.PushTransform)
        {
            _currentTransform = closed.SavedTransform;
        }

        _commands.Add(command);
    }
}
