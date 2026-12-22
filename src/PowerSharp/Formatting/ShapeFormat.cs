// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Shapes;

namespace PowerSharp.Formatting;

/// <summary>
/// The declared formatting of an auto shape, a text box, a connector or a picture frame: the formatting part of its shape
/// properties (<c>p:spPr</c>, ECMA-376 Part 1 §20.1.2.2.35; spec 10 section 3.3, IR-FMT-003). Geometry and the transform of
/// <c>p:spPr</c> belong to the shape (chapter 09).
/// </summary>
/// <remarks>
/// <para>
/// A shape owns exactly one <see cref="ShapeFormat"/> for its whole life, reached through its <c>Format</c> property, so a caller
/// can always write <c>shape.Format.Fill = …</c>. Every member is a declared value: <see langword="null"/> means that the shape
/// declares nothing and the value is inherited (IR-FMT-002). Formatting records are immutable and shared; the owner replaces them
/// as a whole (spec 10 section 3.4 invariant 4), so assigning a record equal to the current one changes nothing and any other
/// assignment records one mutation that a transaction can roll back.
/// </para>
/// <para>
/// Every assignment is one mutation. What the file had in an element that no record holds, such as the extensions of <c>a:ln</c>,
/// stays with the member while the member keeps its kind, and goes when the member is removed. The members of spec 10 section 3.3 that
/// this type does not have yet are <c>GetEffective</c> (S10.10), <c>CopyTo</c> and <c>Materialize</c> (S10.12).
/// </para>
/// <para>
/// Content of <c>p:spPr</c> that the model does not understand is kept in <see cref="ModelNode.Preserved"/> in the order of the
/// file: the extensions of <c>p:spPr/a:extLst</c> at the extension-list anchor, and unknown children and attributes at their own
/// anchors (SR-FMT-111). The Office hidden-formatting extensions are among them and are also exposed read-only through
/// <see cref="Hidden"/> (FR-FMT-004, SR-FMT-110).
/// </para>
/// </remarks>
public sealed partial class ShapeFormat : ModelNode
{
    private Fill? _fill;
    private LineProperties? _line;
    private EffectProperties? _effects;
    private Scene3D? _scene3D;
    private Shape3D? _shape3D;

    // What the read kept beside the records; a setter replaces it in the same mutation as the member it belongs to.
    private ShapeFormatReadDetails _details = ShapeFormatReadDetails.Empty;

    /// <summary>Initializes formatting that declares nothing. The shape that owns it creates it.</summary>
    internal ShapeFormat()
    {
    }

    /// <summary>
    /// Gets or sets the declared fill of the shape (the <c>EG_FillProperties</c> child of <c>p:spPr</c>), or <see langword="null"/>
    /// when the shape declares none and the fill comes from its style, its placeholder or the theme. <see cref="Fill.None"/> is a
    /// declared <c>a:noFill</c> and is distinct from <see langword="null"/>.
    /// </summary>
    /// <remarks>Assigning a fill equal to the current one changes nothing; assigning <see langword="null"/> removes the declared fill.</remarks>
    public Fill? Fill
    {
        get => _fill;
        set => Change(ref _fill, value, _details.ForFill(_fill, value));
    }

    /// <summary>
    /// Gets or sets the declared line of the shape (<c>a:ln</c>), or <see langword="null"/> when the shape declares none and the line comes from its style, its placeholder or the theme. A line whose
    /// <see cref="LineProperties.Fill"/> is <see cref="Fill.None"/> is a declared absence of a line and is distinct from <see langword="null"/>; a line without a member leaves that member to inheritance.
    /// </summary>
    /// <remarks>Assigning a line equal to the current one changes nothing; assigning <see langword="null"/> removes the declared line with its extensions. Use <see cref="UpdateLine"/> to change single members.</remarks>
    public LineProperties? Line
    {
        get => _line;
        set => Change(ref _line, value, _details.ForLine(value));
    }

    /// <summary>
    /// Gets or sets the declared effects of the shape (the <c>EG_EffectProperties</c> child of <c>p:spPr</c>), or <see langword="null"/> when the shape declares none and the effects come from its style, its
    /// placeholder or the theme. <see cref="EffectList.Empty"/> is a declared <c>a:effectLst</c> without effects, which switches inherited effects off, and is distinct from <see langword="null"/>.
    /// </summary>
    /// <remarks>An <see cref="EffectDag"/> comes from a file and can be replaced or removed, not edited. Assigning effects equal to the current ones changes nothing.</remarks>
    public EffectProperties? Effects
    {
        get => _effects;
        set => Change(ref _effects, value, _details.ForEffects(value));
    }

    /// <summary>Gets or sets the declared 3D scene of the shape (<c>a:scene3d</c>: camera, light rig and backdrop), or <see langword="null"/> when the shape declares none and the scene is inherited.</summary>
    /// <remarks>Assigning a scene equal to the current one changes nothing.</remarks>
    public Scene3D? Scene3D
    {
        get => _scene3D;
        set => Change(ref _scene3D, value, _details.ForScene3D(value));
    }

    /// <summary>Gets or sets the declared 3D of the shape itself (<c>a:sp3d</c>: bevels, extrusion, contour and material), or <see langword="null"/> when the shape declares none and it is inherited.</summary>
    /// <remarks>Assigning a value equal to the current one changes nothing.</remarks>
    public Shape3D? Shape3D
    {
        get => _shape3D;
        set => Change(ref _shape3D, value, _details.ForShape3D(value));
    }

    /// <summary>
    /// Gets the hidden formatting that PowerPoint kept when the user switched a fill, line, effect or 3D setting off
    /// (<c>a14:hiddenFill</c>, <c>a14:hiddenLine</c>, <c>a14:hiddenEffects</c>, <c>a14:hiddenScene3d</c>, <c>a14:hiddenSp3d</c> in
    /// <c>p:spPr/a:extLst</c>, FR-FMT-004, SR-FMT-110), or <see langword="null"/> when the shape has none. It is a read-only
    /// view of the preserved extensions, which stay in <see cref="ModelNode.Preserved"/> with their URIs and their place in the list.
    /// </summary>
    public HiddenFormatting? Hidden => HiddenFormatting.Find(this);

    /// <summary>Gets a value indicating whether the shape declares no formatting and keeps no preserved content, so a writer can omit the formatting of <c>p:spPr</c>.</summary>
    internal bool IsEmpty => _fill is null && _line is null && _effects is null && _scene3D is null && _shape3D is null && !HasPreserved;

    /// <summary>Gets what the read of <c>p:spPr</c> kept beside the records; <see cref="ShapeFormatReadDetails.Empty"/> for formatting that was not read.</summary>
    internal ShapeFormatReadDetails ReadDetails => _details;

    /// <inheritdoc/>
    internal override string DiagnosticName => Parent is { } owner ? "the formatting of " + owner.DiagnosticName : nameof(ShapeFormat);

    /// <inheritdoc/>
    internal override void BeforeChangeRecorded()
    {
        (Parent as Charts.ChartElement)?.MarkChanged();
    }

    /// <summary>
    /// Changes members of the declared line: <paramref name="update"/> receives the declared line, or a line that declares nothing when the shape has none, and returns the line to declare, for example
    /// <c>format.UpdateLine(line =&gt; line with { Width = Length.FromPoints(2) })</c>.
    /// </summary>
    /// <param name="update">Gives the new line. It sees declared values only, not inherited ones.</param>
    /// <remarks>It is the assignment of <see cref="Line"/>: one mutation, and none when the line is equal. When <paramref name="update"/> throws, nothing changes.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="update"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="update"/> returned <see langword="null"/>; assign <see langword="null"/> to <see cref="Line"/> to remove the line.</exception>
    public void UpdateLine(Func<LineProperties, LineProperties> update)
    {
        ArgumentNullException.ThrowIfNull(update);
        Line = update(_line ?? new LineProperties())
            ?? throw new InvalidOperationException("The update of the line returned null; assign null to Line to remove the declared line.");
    }

    /// <summary>Gives the formatting what the reader kept beside the records. Only the reader of <c>p:spPr</c> calls it, after it set the members.</summary>
    /// <param name="details">The details.</param>
    internal void SetReadDetails(ShapeFormatReadDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        _ = ModelProperty.Set(this, ref _details, details);
    }

    /// <summary>
    /// Makes this formatting the copy of another one, as one mutation, for the clone of a shape: every declared member, what the read kept beside the records, and the preserved content of <c>p:spPr</c>. The records and
    /// payloads are immutable and are shared; image handles stay those of the presentation of <paramref name="source"/>.
    /// </summary>
    /// <param name="source">The formatting to copy; copying itself changes nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    internal void CopyStateFrom(ShapeFormat source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ReferenceEquals(source, this))
        {
            return;
        }

        using var batch = ChangeBatch.Begin(this);
        _ = ModelProperty.Set(this, ref _fill, source._fill);
        _ = ModelProperty.Set(this, ref _line, source._line);
        _ = ModelProperty.Set(this, ref _effects, source._effects);
        _ = ModelProperty.Set(this, ref _scene3D, source._scene3D);
        _ = ModelProperty.Set(this, ref _shape3D, source._shape3D);
        _ = ModelProperty.Set(this, ref _details, source._details);
        CopyPreserved(source, this);
    }

    /// <summary>Gives the detached copy of a formatting the images of another presentation. The images are the same, so what the read kept beside the records stays.</summary>
    /// <param name="mapFill">Gives the fill with the images of the other presentation.</param>
    /// <param name="mapEffects">Gives the effects with the images of the other presentation.</param>
    internal void MapImages(Func<Fill, Fill> mapFill, Func<EffectProperties?, EffectProperties?> mapEffects)
    {
        // Not through the setters: a fill with the same image of another presentation equals the old one.
        _fill = _fill is null ? null : mapFill(_fill);
        _effects = mapEffects(_effects);
    }

    /// <summary>Makes the preserved content of a node that of another one.</summary>
    /// <param name="source">The node to copy.</param>
    /// <param name="target">The node that receives the payloads.</param>
    internal static void CopyPreserved(ModelNode source, ModelNode target)
    {
        target.PreservedOrNull?.Clear();
        if (source.PreservedOrNull is { } content)
        {
            foreach (PreservedPayload payload in content)
            {
                target.Preserved.Add(payload);
            }
        }
    }

    /// <summary>
    /// Returns the formatting of <paramref name="owner"/> held in <paramref name="slot"/>, creating and attaching it the first time.
    /// Shape kinds that own a <see cref="ShapeFormat"/> (auto shapes, connectors and, from chapter 14, picture frames) call this from
    /// their <c>Format</c> property; the first read from several threads at once yields one instance.
    /// </summary>
    /// <param name="owner">The shape that owns the formatting.</param>
    /// <param name="slot">The field of <paramref name="owner"/> that holds it, <see langword="null"/> until it is first needed.</param>
    /// <returns>The formatting, never <see langword="null"/>.</returns>
    internal static ShapeFormat GetOrCreate(ModelNode owner, ref ShapeFormat? slot)
    {
        ShapeFormat? existing = Volatile.Read(ref slot);
        if (existing is not null)
        {
            return existing;
        }

        // Attaching a node that the shape holds for its whole life is not a mutation and is not versioned (ModelNode.Adopt).
        var created = new ShapeFormat();
        created.AttachTo(owner);
        return Interlocked.CompareExchange(ref slot, created, null) ?? created;
    }

    // Replaces a member, with the details that belong to it, as one mutation; an equal value changes neither.
    private void Change<T>(ref T? field, T? value, ShapeFormatReadDetails details)
        where T : class
    {
        if (Equals(field, value))
        {
            return;
        }

        if (!ReferenceEquals(details, _details))
        {
            ModelProperty.WillSet(this, ref _details);
            _details = details;
        }

        _ = ModelProperty.Set(this, ref field, value);
    }
}
