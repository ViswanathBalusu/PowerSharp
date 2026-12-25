// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Layers.Reference;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

// The resource tables are closed over the types of DisplayList in BuilderResources.cs; the aliases that stand in for the types
// that later stories define live there.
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
/// <see cref="Build"/> hands the recorded commands and the resources to a new <see cref="DisplayList"/> and resets the builder to
/// an empty page of the same size, background and description, so one builder can produce several pages and a finished list never
/// changes. Every command gets conservative bounds in the space of the builder (FR-DLS-016): the painted area of a drawing command, the
/// whole scope for the opening and closing commands of a scope; <see cref="DisplayList.CommandBounds"/> returns them, and the rules are
/// those of <c>BoundsTracker</c>. A builder is not thread-safe.
/// </para>
/// <para>
/// Commands that cannot change a pixel are not recorded (FR-DLS-018, <c>NoOpFilter</c>): a fill or stroke of a path without verbs, any
/// drawing command inside a clip whose bounds are empty, and a layer with opacity 0 together with everything inside it. A dropped scope
/// stays on the scope stack, so <see cref="PopLayer"/> and the other closing methods are still checked, but neither its opening nor its
/// closing command is recorded. <c>Link</c> commands and tag, artifact, element and transform scopes are always kept. Arguments are
/// validated before a command is dropped, so a dropped command is as invalid as a recorded one; <see cref="DisplayList.DroppedCommandCount"/>
/// reports how many commands were left out.
/// </para>
/// <para>
/// <see cref="BeginElement"/>/<see cref="EndElement"/> record element annotations (FR-DLS-019) that draw nothing and may nest; the scope
/// bounds of an annotation are the bounds of everything drawn inside it, and <see cref="DisplayList.Elements"/> lists them.
/// </para>
/// <para>
/// Resources are added first and drawn by ID: <see cref="AddPath"/>, <see cref="AddPaint"/> and <see cref="AddStroke"/> return the
/// ID that <see cref="FillPath"/>, <see cref="StrokePath"/>, <see cref="PushClip"/>, <see cref="DrawList"/> and the other
/// commands take. Resources are interned (FR-DLS-011, FR-DLS-014): adding a resource that is structurally equal to one added before,
/// with every number compared by its bit pattern (so <c>0</c> and <c>-0</c> differ), returns the earlier ID and stores nothing, and IDs
/// are assigned in order of first use, so the same sequence of calls always yields the same IDs. Every entry point checks its arguments before it records anything (FR-DLS-010, FR-DLS-013): a number must be
/// finite, an opacity must be in [0, 1], and an ID must have been issued by this builder, otherwise the call throws
/// <see cref="ArgumentOutOfRangeException"/> naming the parameter and the field, and the builder is unchanged. Values that are
/// validated when they are created (stroke styles, paints, layer parameters) cannot be invalid when they arrive.
/// </para>
/// <para>
/// A paint transform may be singular, so it is not an argument error. Paint space is the paint transform times
/// <see cref="CurrentTransform"/> (<see cref="PaintSpace"/>); a fill, a stroke or a glyph run whose paint space cannot be inverted
/// draws nothing, so the builder drops the command and reports <c>PS0304</c> (a warning with the page index, the paint kind and the
/// command) to <see cref="Diagnostics"/> (FR-DLS-037). The builder is unchanged by a dropped command, and a solid paint is never
/// dropped.
/// </para>
/// <para>
/// Reusable content is recorded in a sub-list: <see cref="BeginSubList"/> returns a builder for it that shares this builder's
/// resource tables, and <see cref="EndSubList"/> on that builder finishes it and returns the <see cref="SubListId"/> that
/// <see cref="DrawList"/>, <see cref="PatternPaint.FromSubList(SubListId, RectangleF, Matrix3x2?)"/> and <see cref="SoftMask"/>
/// take (FR-DLS-015).
/// </para>
/// </remarks>
public sealed partial class DisplayListBuilder
{
    private readonly PooledBuffer<Command> _commands = new();
    private readonly CommandPayloadWriter _payloads = new();
    private readonly ScopeStack _scopes = new();
    private readonly BoundsTracker _bounds = new();
    private readonly NoOpFilter _noOps = new();
    private BuilderLimits _limits;
    private BuilderResources _resources;
    private Matrix3x2 _currentTransform = Matrix3x2.Identity;
    private int _depthBelow;
    private int _recordedScopes;
    private long? _commandBudget;

    /// <summary>Creates a builder for a page.</summary>
    /// <param name="pageSize">The size of the page in points.</param>
    /// <param name="info">The description of the page; the default is the first slide with an empty label.</param>
    /// <param name="background">The color that fills the page before the first command, or <see langword="null"/> for a transparent page.</param>
    /// <param name="diagnostics">
    /// The reporter that receives the diagnostics of the builder (<c>PS0304</c>, FR-DLS-037; <c>PS0511</c> when a size limit is exceeded,
    /// FR-DLS-017), or <see langword="null"/> to drop the affected commands silently. Sub-list builders share it.
    /// </param>
    /// <param name="limits">
    /// The resource limits of the operation, which bound the commands, path points, resources per kind and sub-list depth that the builder
    /// accepts (FR-DLS-017), or <see langword="null"/> for the <see cref="ResourceLimits.Server"/> values. Sub-list builders share them.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="pageSize"/> is NaN, infinite or negative, or <paramref name="background"/> has a NaN or infinite component.
    /// </exception>
    public DisplayListBuilder(SizeF pageSize, PageInfo info = default, ColorF? background = null, DiagnosticsReporter? diagnostics = null, ResourceLimits? limits = null)
    {
        Validate(pageSize, background);
        PageSize = pageSize;
        Info = info;
        Background = background;
        Diagnostics = diagnostics;
        _limits = new BuilderLimits(limits, diagnostics, info);
        _resources = new BuilderResources(_limits);
    }

    internal static void Validate(SizeF pageSize, ColorF? background)
    {
        if (!pageSize.IsFinite || pageSize.Width < 0f || pageSize.Height < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), pageSize, "The page size must be finite and not negative.");
        }

        if (background is { } color && !(float.IsFinite(color.R) && float.IsFinite(color.G) && float.IsFinite(color.B) && float.IsFinite(color.A)))
        {
            throw new ArgumentOutOfRangeException(nameof(background), color, "The background color has a NaN or infinite component.");
        }
    }

    /// <summary>Gets the reporter that receives the diagnostics of the builder, or <see langword="null"/> when there is none.</summary>
    public DiagnosticsReporter? Diagnostics { get; private set; }

    /// <summary>Gets the size of the page in points.</summary>
    public SizeF PageSize { get; private set; }

    /// <summary>Gets the description of the page.</summary>
    public PageInfo Info { get; private set; }

    /// <summary>Gets the color that fills the page before the first command, or <see langword="null"/> for a transparent page.</summary>
    public ColorF? Background { get; private set; }

    /// <summary>Gets the number of commands recorded since the builder was created or last built.</summary>
    public int CommandCount => _commands.Count;

    /// <summary>
    /// Gets the most commands that the builder records, or <see langword="null"/> (the default) for no budget. The builder keeps room for the
    /// commands that close the open scopes. The first command that does not fit and every later one are dropped, so the list stays balanced and
    /// no call fails; <see cref="IsCommandBudgetSpent"/> tells that it happened. Sub-lists count their own commands and have no budget.
    /// </summary>
    /// <remarks>A budget above <see cref="ResourceLimits.MaxDisplayListCommands"/> has no effect: that limit still throws.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value set is negative.</exception>
    public long? CommandBudget
    {
        get => _commandBudget;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value ?? 0, nameof(CommandBudget));
            _commandBudget = value;
        }
    }

    /// <summary>Gets a value that tells whether commands were dropped because of <see cref="CommandBudget"/>.</summary>
    public bool IsCommandBudgetSpent { get; private set; }

    /// <summary>Gets the number of scopes that are open now.</summary>
    public int ScopeDepth => _scopes.Count;

    /// <summary>Gets the transform that maps the coordinates of the next drawing command to page space: the product of the open transform scopes.</summary>
    public Matrix3x2 CurrentTransform => _currentTransform;

    /// <summary>Pre-multiplies the current transform by a matrix and opens a transform scope.</summary>
    /// <param name="transform">The matrix in the row-vector convention; it applies to a point before the current transform does.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An entry of <paramref name="transform"/> is NaN or infinite, or the product with the current transform is not finite.
    /// </exception>
    public void PushTransform(Matrix3x2 transform)
    {
        EnsureRecording();
        BuilderValidation.RequireFinite(transform, nameof(transform));
        Matrix3x2 saved = _currentTransform;
        var composed = Matrix3x2.Multiply(transform, saved);
        BuilderValidation.RequireComposed(composed, nameof(transform));
        if (!TakeRoom(opensScope: true))
        {
            OpenDropped(Opcode.PushTransform);
            return;
        }

        Command command = _payloads.PushTransform(transform);
        Open(command, saved);
        _currentTransform = composed;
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
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="path"/> was not issued by this builder, or <paramref name="fillRule"/> is not defined.</exception>
    public void PushClip(PathId path, FillRule fillRule = FillRule.NonZero, bool antialias = true)
    {
        EnsureRecording();
        BuilderValidation.RequirePath(_resources, path, nameof(path));
        if (_noOps.IsHidden)
        {
            OpenDropped(Opcode.PushClip);
            return;
        }

        BoundsTracker.Box clip = BoundsTracker.OfPath(_resources.PathAt(path), _currentTransform);
        if (!TakeRoom(opensScope: true))
        {
            OpenDropped(Opcode.PushClip);
            return;
        }

        Open(Command.PushClip(path, fillRule, antialias), default, clip);
    }

    /// <summary>Intersects the clip with the outlines of a glyph run and opens a clip scope.</summary>
    /// <param name="glyphRun">The glyph run whose outlines clip.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphRun"/> was not issued by this builder.</exception>
    public void PushClipGlyphs(GlyphRunId glyphRun)
    {
        EnsureRecording();
        BuilderValidation.RequireGlyphRun(_resources, glyphRun, nameof(glyphRun));
        if (_noOps.IsHidden)
        {
            OpenDropped(Opcode.PushClipGlyphs);
            return;
        }

        BoundsTracker.Box clip = BoundsTracker.OfGlyphRun(_resources.GlyphRunAt(glyphRun), null, _currentTransform);
        if (!TakeRoom(opensScope: true))
        {
            OpenDropped(Opcode.PushClipGlyphs);
            return;
        }

        Open(Command.PushClipGlyphs(glyphRun), default, clip);
    }

    /// <summary>Closes the innermost scope, which must be a <see cref="PushClip"/> or <see cref="PushClipGlyphs"/> scope, and restores the previous clip.</summary>
    /// <exception cref="InvalidOperationException">The innermost open scope is not a clip scope, or no scope is open.</exception>
    public void PopClip()
    {
        Close(Opcode.PopClip, Command.PopClip());
    }

    /// <summary>Starts an offscreen group that is composited when the layer scope closes.</summary>
    /// <param name="parameters">The opacity, blend mode, isolation, clip, mask, effects and bounds hint of the group.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The clip path, the paint of a fill-overlay effect or the sub-list of the soft mask was not issued by this builder, or the opacity
    /// is outside [0, 1].
    /// </exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The soft mask refers to a sub-list nested deeper than the limit.</exception>
    public void PushLayer(LayerParams parameters)
    {
        EnsureRecording();
        BuilderValidation.RequireOpacity(parameters.Opacity, "parameters.Opacity");
        int depth = 0;
        if (parameters.ClipPathId is { } clip)
        {
            BuilderValidation.RequirePath(_resources, clip, nameof(parameters), "parameters.ClipPathId");
        }

        if (parameters.Mask is { } mask)
        {
            depth = BuilderValidation.RequireSubList(_resources, mask.SubList, nameof(parameters), "parameters.Mask.SubList");
        }

        if (parameters.Effects is { } effects)
        {
            for (int i = 0; i < effects.Count; i++)
            {
                if (effects[i] is FillOverlayEffect overlay)
                {
                    string field = string.Create(CultureInfo.InvariantCulture, $"parameters.Effects[{i}].Paint");
                    BuilderValidation.RequirePaint(_resources, overlay.Paint, nameof(parameters), field);
                    depth = Math.Max(depth, _resources.DepthOf(overlay.Paint));
                }
            }
        }

        if ((parameters.Opacity == 0f && Compositor.KeepsBackdropWhereSourceIsTransparent(parameters.Composite)) || _noOps.IsHidden)
        {
            // A layer with opacity 0 composites nothing, and neither does a layer inside one (FR-DLS-018). An operator that
            // clears or replaces the backdrop under a transparent source (Clear, Copy, SourceIn and others) still changes pixels.
            OpenDropped(Opcode.PushLayer);
            _noOps.EnterHiddenLayer();
            return;
        }

        BoundsTracker.Box layerClip = parameters.ClipPathId is { } clipPath
            ? BoundsTracker.OfPath(_resources.PathAt(clipPath), _currentTransform)
            : BoundsTracker.Box.Unbounded;
        if (!TakeRoom(opensScope: true))
        {
            OpenDropped(Opcode.PushLayer);
            _noOps.EnterHiddenLayer();
            return;
        }

        parameters = Filter(parameters);
        Command command = _payloads.PushLayer(parameters);
        _scopes.Push(command.Opcode, _commands.Count, default);
        _commands.Add(command);
        _recordedScopes++;
        _bounds.OpenLayer(parameters, layerClip);
        NoteDepth(depth);
    }

    /// <summary>Closes the innermost scope, which must be a <see cref="PushLayer"/> scope, and composites the group.</summary>
    /// <exception cref="InvalidOperationException">The innermost open scope is not a layer scope, or no scope is open.</exception>
    public void PopLayer()
    {
        Close(Opcode.PopLayer, Command.PopLayer());
    }

    /// <summary>Opens a logical structure element for PDF/UA and HTML.</summary>
    /// <param name="tag">The structure tag.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tag"/> was not issued by this builder.</exception>
    public void BeginTag(TagId tag)
    {
        EnsureRecording();
        BuilderValidation.RequireTag(_resources, tag, nameof(tag));
        NoteStructure();
        if (!TakeRoom(opensScope: true))
        {
            OpenDropped(Opcode.BeginTag);
            return;
        }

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
        EnsureRecording();
        if (!TakeRoom(opensScope: true))
        {
            OpenDropped(Opcode.BeginArtifact);
            return;
        }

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
        EnsureRecording();
        NoteStructure();
        if (!TakeRoom(opensScope: true))
        {
            OpenDropped(Opcode.BeginElement);
            return;
        }

        Open(_payloads.BeginElement(elementRef), default);
    }

    private void NoteStructure()
    {
        if (StructureViolation is { } violation)
        {
            violation.Value = true;
        }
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
    /// <exception cref="InvalidOperationException">
    /// The builder records a sub-list (<see cref="IsSubList"/>); finish it with <see cref="EndSubList"/>.
    /// </exception>
    public DisplayList Build()
    {
        EnsureNotPooled();
        if (_isSubList)
        {
            throw new InvalidOperationException("A sub-list builder cannot build a display list; finish the sub-list with EndSubList.");
        }

        if (_scopes.Count != 0)
        {
            throw new InvalidOperationException("The display list cannot be built: " + _scopes.DescribeOpenScopes());
        }

        var list = new DisplayList(
            PageSize,
            Background,
            Info,
            _commands.ToArray(),
            _bounds.ToArray(),
            _resources.Freeze(),
            _payloads.Build(),
            (int)Math.Min(int.MaxValue, _noOps.Dropped + _resources.DroppedInSubLists));
        Empty();
        return list;
    }

    private void Empty()
    {
        _commands.Clear();
        _payloads.Clear();
        _bounds.Clear();
        _noOps.Reset();
        _resources = new BuilderResources(_limits, _resources.Close());
        _currentTransform = Matrix3x2.Identity;
        _depthBelow = 0;
        IsCommandBudgetSpent = false;
    }

    /// <summary>Tells the builder how much is coming, so that it takes arrays of that size at once and copies nothing while it records.</summary>
    /// <param name="commands">The number of commands that are expected.</param>
    /// <param name="resources">The number of paths and of paints that are expected.</param>
    /// <remarks>Both are hints: less or more may follow.</remarks>
    internal void EnsureCapacity(int commands, int resources = 0)
    {
        EnsureRecording();
        _commands.EnsureCapacity(commands);
        _bounds.EnsureCapacity(commands);
        _resources.EnsureCapacity(resources);
    }

    /// <summary>
    /// Closes the innermost scopes until <paramref name="depth"/> are left open. It repairs the builder after drawing code failed between the
    /// opening and the closing command of a scope.
    /// </summary>
    /// <param name="depth">The value of <see cref="ScopeDepth"/> to return to. Nothing happens when no more scopes are open.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="depth"/> is negative.</exception>
    /// <exception cref="ResourceLimitExceededException">A closing command does not fit into the limit of the builder; it always fits into <see cref="CommandBudget"/>.</exception>
    public void CloseScopesTo(int depth)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(depth);
        while (_scopes.Count > depth)
        {
            ScopeStack.Entry innermost = _scopes.Innermost;
            CloseScope(innermost.Opening, innermost.CommandIndex, _scopes.Count);
        }
    }

    /// <summary>Adds a path to the resources of the page and returns its ID.</summary>
    /// <param name="path">The path; it is immutable and validated when it is created.</param>
    /// <returns>The ID of the path; adding a path with the same verbs and bit-identical points again returns the same ID.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public PathId AddPath(Path path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _resources.AddPath(path);
    }

    /// <summary>Adds a paint to the resources of the page and returns its ID.</summary>
    /// <param name="paint">The paint. The IDs it holds (a pattern tile, the boundary path of a shape gradient, the image of an image paint) must have been issued by this builder.</param>
    /// <returns>The ID of the paint; adding a paint of the same kind with bit-identical values and the same IDs again returns the same ID.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An ID in <paramref name="paint"/> was not issued by this builder; the message names the field, for example <c>paint.TileSubList</c>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The paint refers to a sub-list nested deeper than the limit.</exception>
    public PaintId AddPaint(Paint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        int depth = 0;
        switch (paint)
        {
            case PatternPaint { TileSubList: { } tile }:
                depth = BuilderValidation.RequireSubList(_resources, tile, nameof(paint), "paint.TileSubList");
                break;
            case PatternPaint { TileImage: { } tileImage }:
                BuilderValidation.RequireImage(_resources, tileImage, nameof(paint), "paint.TileImage");
                break;
            case ShapeGradientPaint shape:
                BuilderValidation.RequirePath(_resources, shape.Boundary, nameof(paint), "paint.Boundary");
                break;
            case ImagePaint image:
                BuilderValidation.RequireImage(_resources, image.Image, nameof(paint), "paint.Image");
                break;
            default:
                break;
        }

        return _resources.AddPaint(paint, depth);
    }

    /// <summary>Adds a stroke style to the resources of the page and returns its ID.</summary>
    /// <param name="stroke">The stroke style; it is immutable and validated when it is created.</param>
    /// <returns>The ID of the stroke style; adding a style with bit-identical values again returns the same ID.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stroke"/> is <see langword="null"/>.</exception>
    public StrokeId AddStroke(StrokeStyle stroke)
    {
        ArgumentNullException.ThrowIfNull(stroke);
        return _resources.AddStroke(stroke);
    }

    /// <summary>Fills a path with a paint.</summary>
    /// <param name="path">The path to fill.</param>
    /// <param name="paint">The paint.</param>
    /// <param name="fillRule">The rule that decides what is inside the path.</param>
    /// <remarks>
    /// The command is dropped, and <c>PS0304</c> is reported to <see cref="Diagnostics"/>, when the paint space (the paint transform
    /// times <see cref="CurrentTransform"/>, see <see cref="PaintSpace"/>) cannot be inverted (FR-DLS-037).
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="path"/> or <paramref name="paint"/> was not issued by this builder, or <paramref name="fillRule"/> is not defined.</exception>
    /// <exception cref="DiagnosticAbortedException">Reporting <c>PS0304</c> aborted the operation; the command is not recorded.</exception>
    public void FillPath(PathId path, PaintId paint, FillRule fillRule = FillRule.NonZero)
    {
        EnsureRecording();
        BuilderValidation.RequirePath(_resources, path, nameof(path));
        BuilderValidation.RequirePaint(_resources, paint, nameof(paint));
        if (_noOps.CannotDraw(_resources.PathAt(path), _bounds))
        {
            _noOps.Drop();
            return;
        }

        paint = Filter(paint, PaintRole.Fill);
        if (!BuilderValidation.RequireInvertiblePaintSpace(Diagnostics, Info, _resources.PaintAt(paint), _currentTransform, nameof(FillPath)))
        {
            return;
        }

        BoundsTracker.Box bounds = BoundsTracker.OfPath(_resources.PathAt(path), _currentTransform);
        if (!TakeRoom(opensScope: false))
        {
            _noOps.Drop();
            return;
        }

        var command = Command.FillPath(path, paint, fillRule);
        _commands.Add(command);
        _bounds.Paint(bounds);
        NoteDepth(_resources.DepthOf(paint));
    }

    /// <summary>Strokes a path, centering the stroke on the outline.</summary>
    /// <param name="path">The path to stroke.</param>
    /// <param name="stroke">The stroke style: width, caps, joins and dashes.</param>
    /// <param name="paint">The paint of the stroke.</param>
    /// <remarks>
    /// The command is dropped, and <c>PS0304</c> is reported to <see cref="Diagnostics"/>, when the paint space cannot be inverted
    /// (FR-DLS-037); see <see cref="FillPath"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="path"/>, <paramref name="stroke"/> or <paramref name="paint"/> was not issued by this builder.</exception>
    /// <exception cref="DiagnosticAbortedException">Reporting <c>PS0304</c> aborted the operation; the command is not recorded.</exception>
    public void StrokePath(PathId path, StrokeId stroke, PaintId paint)
    {
        EnsureRecording();
        BuilderValidation.RequirePath(_resources, path, nameof(path));
        BuilderValidation.RequireStroke(_resources, stroke, nameof(stroke));
        BuilderValidation.RequirePaint(_resources, paint, nameof(paint));
        if (_noOps.CannotDraw(_resources.PathAt(path), _bounds))
        {
            _noOps.Drop();
            return;
        }

        paint = Filter(paint, PaintRole.Line);
        if (!BuilderValidation.RequireInvertiblePaintSpace(Diagnostics, Info, _resources.PaintAt(paint), _currentTransform, nameof(StrokePath)))
        {
            return;
        }

        BoundsTracker.Box bounds = BoundsTracker.OfStroke(_resources.PathAt(path), _resources.StrokeAt(stroke), _currentTransform);
        if (!TakeRoom(opensScope: false))
        {
            _noOps.Drop();
            return;
        }

        _commands.Add(Command.StrokePath(path, stroke, paint));
        _bounds.Paint(bounds);
        NoteDepth(_resources.DepthOf(paint));
    }

    /// <summary>Draws an image resource.</summary>
    /// <param name="image">The image.</param>
    /// <param name="transform">The matrix that maps the unit square to the destination parallelogram in the current space.</param>
    /// <param name="sourceRect">The normalized source rectangle of the image; it may extend beyond [0, 1].</param>
    /// <param name="interpolation">The resampling filter.</param>
    /// <param name="opacity">The opacity in [0, 1].</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="image"/> was not issued by this builder; an entry of <paramref name="transform"/> or a field of
    /// <paramref name="sourceRect"/> is NaN or infinite, or its size is negative; <paramref name="opacity"/> is NaN or outside [0, 1];
    /// <paramref name="interpolation"/> is not defined.
    /// </exception>
    public void DrawImage(
        ImageId image,
        Matrix3x2 transform,
        RectangleF sourceRect,
        ImageInterpolation interpolation = ImageInterpolation.Bilinear,
        float opacity = 1f)
    {
        EnsureRecording();
        BuilderValidation.RequireImage(_resources, image, nameof(image));
        BuilderValidation.RequireFinite(transform, nameof(transform));
        BuilderValidation.RequireRectangle(sourceRect, nameof(sourceRect));
        BuilderValidation.RequireOpacity(opacity, nameof(opacity));
        if (_noOps.CannotDraw(_bounds))
        {
            _noOps.Drop();
            return;
        }

        if (!TakeRoom(opensScope: false))
        {
            _noOps.Drop();
            return;
        }

        image = Filter(image, PaintRole.Picture);
        _commands.Add(_payloads.DrawImage(image, transform, sourceRect, interpolation, opacity));
        _bounds.Paint(BoundsTracker.OfImage(transform, _currentTransform));
    }

    /// <summary>Draws a glyph run.</summary>
    /// <param name="glyphRun">The glyph run.</param>
    /// <param name="fillPaint">The paint of the glyph fill, or <see langword="null"/> for none.</param>
    /// <param name="stroke">The stroke style of the glyph outline, or <see langword="null"/> for no stroke; with <paramref name="strokePaint"/>.</param>
    /// <param name="strokePaint">The paint of the glyph stroke, or <see langword="null"/> for no stroke; with <paramref name="stroke"/>.</param>
    /// <remarks>
    /// The whole command is dropped when the paint space of the fill paint or of the stroke paint cannot be inverted (FR-DLS-037);
    /// <c>PS0304</c> is reported to <see cref="Diagnostics"/> for each such paint. See <see cref="FillPath"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">An ID was not issued by this builder.</exception>
    /// <exception cref="ArgumentException">Exactly one of <paramref name="stroke"/> and <paramref name="strokePaint"/> is given.</exception>
    /// <exception cref="DiagnosticAbortedException">Reporting <c>PS0304</c> aborted the operation; the command is not recorded.</exception>
    public void DrawGlyphRun(GlyphRunId glyphRun, PaintId? fillPaint = null, StrokeId? stroke = null, PaintId? strokePaint = null)
    {
        EnsureRecording();
        BuilderValidation.RequireGlyphRun(_resources, glyphRun, nameof(glyphRun));
        int depth = 0;
        if (fillPaint is { } fill)
        {
            BuilderValidation.RequirePaint(_resources, fill, nameof(fillPaint));
            depth = _resources.DepthOf(fill);
        }

        if (stroke is { } strokeId)
        {
            BuilderValidation.RequireStroke(_resources, strokeId, nameof(stroke));
        }

        if (strokePaint is { } outline)
        {
            BuilderValidation.RequirePaint(_resources, outline, nameof(strokePaint));
            depth = Math.Max(depth, _resources.DepthOf(outline));
        }

        // The pairing is an argument error and wins over a drop; every paint is checked before the command is dropped, so that each
        // unusable paint is reported.
        if (stroke.HasValue != strokePaint.HasValue)
        {
            throw new ArgumentException("A glyph-run stroke needs both a stroke style and a stroke paint, or neither.", stroke.HasValue ? nameof(strokePaint) : nameof(stroke));
        }

        if (_noOps.CannotDraw(_bounds))
        {
            _noOps.Drop();
            return;
        }

        fillPaint = fillPaint is { } filled ? Filter(filled, PaintRole.Text) : null;
        strokePaint = strokePaint is { } stroked ? Filter(stroked, PaintRole.Text) : null;
        bool fillUsable = fillPaint is not { } f
            || BuilderValidation.RequireInvertiblePaintSpace(Diagnostics, Info, _resources.PaintAt(f), _currentTransform, nameof(DrawGlyphRun));
        bool strokeUsable = strokePaint is not { } s
            || BuilderValidation.RequireInvertiblePaintSpace(Diagnostics, Info, _resources.PaintAt(s), _currentTransform, nameof(DrawGlyphRun));
        if (!fillUsable || !strokeUsable)
        {
            return;
        }

        StrokeStyle? outlineStyle = stroke is { } strokeStyle ? _resources.StrokeAt(strokeStyle) : null;
        BoundsTracker.Box bounds = BoundsTracker.OfGlyphRun(_resources.GlyphRunAt(glyphRun), outlineStyle, _currentTransform);
        if (!TakeRoom(opensScope: false))
        {
            _noOps.Drop();
            return;
        }

        _commands.Add(_payloads.DrawGlyphRun(glyphRun, fillPaint, stroke, strokePaint));
        _bounds.Paint(bounds);
        NoteDepth(depth);
    }

    /// <summary>Draws a finished sub-list.</summary>
    /// <param name="subList">The sub-list, from <see cref="EndSubList"/> of a builder that was begun with <see cref="BeginSubList"/> on this page.</param>
    /// <param name="transform">The matrix that maps the space of the sub-list to the current space, or <see langword="null"/> for the identity.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="subList"/> was not issued by this builder, which includes a sub-list that is still being recorded; an entry of
    /// <paramref name="transform"/> is NaN or infinite.
    /// </exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// The sub-list is nested deeper than the limit of 32 levels, so drawing it would nest <c>DrawList</c> commands too deeply.
    /// </exception>
    public void DrawList(SubListId subList, Matrix3x2? transform = null)
    {
        EnsureRecording();
        int depth = BuilderValidation.RequireSubList(_resources, subList, nameof(subList));
        Matrix3x2 matrix = transform ?? Matrix3x2.Identity;
        BuilderValidation.RequireFinite(matrix, nameof(transform));
        if (_noOps.CannotDraw(_bounds))
        {
            _noOps.Drop();
            return;
        }

        if (!TakeRoom(opensScope: false))
        {
            _noOps.Drop();
            return;
        }

        _commands.Add(_payloads.DrawList(subList, matrix));
        _bounds.Paint(BoundsTracker.OfSubList(_resources.BoundsOf(subList), matrix, _currentTransform));
        NoteDepth(depth);
    }

    /// <summary>Records a clickable region that draws nothing.</summary>
    /// <param name="region">The path of the region, in the current space.</param>
    /// <param name="target">The link target.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="region"/> or <paramref name="target"/> was not issued by this builder.</exception>
    public void Link(PathId region, LinkId target)
    {
        EnsureRecording();
        BuilderValidation.RequirePath(_resources, region, nameof(region));
        BuilderValidation.RequireLink(_resources, target, nameof(target));
        BoundsTracker.Box bounds = BoundsTracker.OfPath(_resources.PathAt(region), _currentTransform);
        if (!TakeRoom(opensScope: false))
        {
            _noOps.Drop();
            return;
        }

        _commands.Add(Command.Link(region, target));
        _bounds.Mark(bounds);
    }

    /// <summary>Adds an image resource to the resources of the page and returns its ID.</summary>
    /// <param name="image">The image resource; it is immutable and validated when it is created.</param>
    /// <returns>The ID of the image; adding an equal image again returns the same ID.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    public ImageId AddImage(ImageResource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return _resources.AddImage(image);
    }

    /// <summary>Adds a glyph run to the resources of the page and returns its ID.</summary>
    /// <param name="glyphRun">The glyph run; it is immutable and validated when it is created.</param>
    /// <returns>The ID of the glyph run; adding an equal run again returns the same ID.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="glyphRun"/> is <see langword="null"/>.</exception>
    public GlyphRunId AddGlyphRun(GlyphRun glyphRun)
    {
        ArgumentNullException.ThrowIfNull(glyphRun);
        return _resources.AddGlyphRun(glyphRun);
    }

    /// <summary>Adds a link target to the resources of the page and returns its ID, for <see cref="Link"/>.</summary>
    /// <param name="link">The link target.</param>
    /// <returns>The ID of the target.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="link"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The page already holds the most link targets (FR-DLS-017).</exception>
    public LinkId AddLink(LinkTarget link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return _resources.AddLink(link);
    }

    /// <summary>Adds a structure tag to the resources of the page and returns its ID.</summary>
    /// <param name="tag">The structure tag; it is immutable and validated when it is created.</param>
    /// <returns>The ID of the tag; every call stores a new tag, because each <see cref="BeginTag"/> scope is its own structure element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// An associated content item of the tag is longer than 1 MiB, the items together are longer than 4 MiB, or the page already holds the
    /// most tags (FR-DLS-017, FR-DLS-101). The payload is rejected, never truncated, and PS0511 goes to the reporter of the builder first.
    /// </exception>
    public TagId AddTag(StructureTag tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        _limits.RequireAssociatedContent(tag);
        return _resources.AddTag(tag);
    }

    // The tables of a display list are typed as object, so resources that are copied from another list arrive as objects. A structure tag
    // that does is checked like one added with AddTag(StructureTag).
    internal ImageId AddImage(object image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return _resources.AddImage(image);
    }

    internal GlyphRunId AddGlyphRun(object glyphRun)
    {
        ArgumentNullException.ThrowIfNull(glyphRun);
        return _resources.AddGlyphRun(glyphRun);
    }

    internal LinkId AddLink(object link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return _resources.AddLink(link);
    }

    internal TagId AddTag(object tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        return tag is StructureTag structureTag ? AddTag(structureTag) : _resources.AddTag(tag);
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

    // A drawing command that uses sub-lists (directly, or through a pattern paint or soft mask) raises the depth of the sub-list that
    // this builder records; depth is the nesting depth of the deepest sub-list the command refers to, 0 for none.
    private void NoteDepth(int depth)
    {
        if (depth > _depthBelow)
        {
            _depthBelow = depth;
        }
    }

    private BuilderScope NewScope(Opcode opening)
    {
        return new BuilderScope(this, opening, _scopes.Innermost.CommandIndex, _scopes.Count);
    }

    // Checked before a command, and before the payload of the command, is created, so that a rejected call leaves the builder unchanged.
    // False means that the budget is spent and the command must be dropped.
    private bool TakeRoom(bool opensScope)
    {
        if (CommandBudget is { } budget)
        {
            IsCommandBudgetSpent |= (long)_commands.Count + _recordedScopes + (opensScope ? 2 : 1) > budget;
            if (IsCommandBudgetSpent)
            {
                return false;
            }
        }

        RequireRoom();
        return true;
    }

    private void RequireRoom()
    {
        _limits.RequireCommandRoom(_commands.Count);
    }

    // Opens a scope that neither clips nor composites: transform, tag, artifact and element scopes.
    private void Open(Command command, Matrix3x2 savedTransform)
    {
        _scopes.Push(command.Opcode, _commands.Count, savedTransform);
        _commands.Add(command);
        _recordedScopes++;
        _bounds.OpenScope();
    }

    // Opens a clip scope; clip is the bounds of the clip in the space of the builder.
    private void Open(Command command, Matrix3x2 savedTransform, BoundsTracker.Box clip)
    {
        _scopes.Push(command.Opcode, _commands.Count, savedTransform);
        _commands.Add(command);
        _recordedScopes++;
        _bounds.OpenClip(clip);
    }

    // Opens the scope of a command that the builder drops (FR-DLS-018): the scope stays on the stack so that the balance is checked, and
    // neither the opening nor the closing command is recorded. The index is the one the opening command would have had.
    private void OpenDropped(Opcode opening)
    {
        _scopes.Push(opening, _commands.Count, default, dropped: true);
        _noOps.Drop();
    }

    private void Close(Opcode closing, Command command)
    {
        EnsureRecording();
        if (_scopes.Count == 0 || !_scopes.Innermost.Dropped)
        {
            RequireRoom();
        }

        if (!_scopes.TryPop(closing, _commands.Count, out ScopeStack.Entry closed, out string? error))
        {
            throw new InvalidOperationException(error);
        }

        if (closed.Dropped)
        {
            _noOps.Drop();
            if (closed.Opening == Opcode.PushLayer)
            {
                _noOps.LeaveHiddenLayer();
            }

            return;
        }

        if (closed.Opening == Opcode.PushTransform)
        {
            _currentTransform = closed.SavedTransform;
        }

        _commands.Add(command);
        _recordedScopes--;
        _bounds.Close();
    }
}
