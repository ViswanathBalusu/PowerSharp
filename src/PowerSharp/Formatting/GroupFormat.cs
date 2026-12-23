// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Shapes;

namespace PowerSharp.Formatting;

/// <summary>
/// The declared formatting of a group: the formatting part of its group shape properties (<c>p:grpSpPr</c>, ECMA-376 Part 1
/// §19.3.1.23; spec 10 section 3.3, IR-FMT-003). The group transform belongs to the group (chapter 09).
/// </summary>
/// <remarks>
/// <para>
/// A group owns exactly one <see cref="GroupFormat"/> for its whole life, reached through <see cref="GroupShape.Format"/>. Every
/// member is a declared value: <see langword="null"/> means the group declares nothing. The fill of a group is what its children
/// that declare <see cref="Fill.Group"/> are painted with.
/// </para>
/// <para>
/// A group has no line and no shape 3D: <c>CT_GroupShapeProperties</c> does not allow them. Every assignment is one mutation that a
/// transaction can roll back, and assigning a value equal to the current one changes nothing.
/// Content of <c>p:grpSpPr</c> that the model does not understand, such as the <c>a14:isCanvas</c> extension until chapter 09 maps
/// it, is kept in <see cref="ModelNode.Preserved"/> in the order of the file (SR-FMT-111).
/// </para>
/// </remarks>
public sealed partial class GroupFormat : ModelNode
{
    private Fill? _fill;
    private EffectProperties? _effects;
    private Scene3D? _scene3D;

    // What the read kept beside the records; a setter replaces it in the same mutation as the member it belongs to.
    private ShapeFormatReadDetails _details = ShapeFormatReadDetails.Empty;

    /// <summary>Initializes formatting that declares nothing. The group that owns it creates it.</summary>
    /// <remarks>Part of the mapping of <c>p:grpSpPr</c> (ECMA-376 Part 1).</remarks>
    internal GroupFormat()
    {
    }

    /// <summary>
    /// Gets or sets the declared fill of the group (the <c>EG_FillProperties</c> child of <c>p:grpSpPr</c>), or
    /// <see langword="null"/> when the group declares none. <see cref="Fill.None"/> is a declared <c>a:noFill</c> and is distinct
    /// from <see langword="null"/>.
    /// </summary>
    /// <remarks>Assigning a fill equal to the current one changes nothing; assigning <see langword="null"/> removes the declared fill.</remarks>
    public Fill? Fill
    {
        get => _fill;
        set => Change(ref _fill, value, _details.ForFill(_fill, value));
    }

    /// <summary>
    /// Gets or sets the declared effects of the group (the <c>EG_EffectProperties</c> child of <c>p:grpSpPr</c>), which apply to the group as a whole, or <see langword="null"/> when the group declares none.
    /// <see cref="EffectList.Empty"/> is a declared <c>a:effectLst</c> without effects and is distinct from <see langword="null"/>.
    /// </summary>
    /// <remarks>An <see cref="EffectDag"/> comes from a file and can be replaced or removed, not edited. Assigning effects equal to the current ones changes nothing.</remarks>
    public EffectProperties? Effects
    {
        get => _effects;
        set => Change(ref _effects, value, _details.ForEffects(value));
    }

    /// <summary>Gets or sets the declared 3D scene of the group (<c>a:scene3d</c>: camera, light rig and backdrop), or <see langword="null"/> when the group declares none.</summary>
    /// <remarks>Assigning a scene equal to the current one changes nothing.</remarks>
    public Scene3D? Scene3D
    {
        get => _scene3D;
        set => Change(ref _scene3D, value, _details.ForScene3D(value));
    }

    /// <summary>Gets a value indicating whether the group declares no formatting and keeps no preserved content, so a writer can omit the formatting of <c>p:grpSpPr</c>.</summary>
    /// <remarks>Part of the mapping of <c>p:grpSpPr</c> (ECMA-376 Part 1).</remarks>
    internal bool IsEmpty => _fill is null && _effects is null && _scene3D is null && !HasPreserved;

    /// <summary>Gets what the read of <c>p:grpSpPr</c> kept beside the records; <see cref="ShapeFormatReadDetails.Empty"/> for formatting that was not read.</summary>
    /// <remarks>Part of the mapping of <c>p:grpSpPr</c> (ECMA-376 Part 1).</remarks>
    internal ShapeFormatReadDetails ReadDetails => _details;

    /// <inheritdoc/>
    internal override string DiagnosticName => Parent is { } owner ? "the formatting of " + owner.DiagnosticName : nameof(GroupFormat);

    /// <summary>Gives the formatting what the reader kept beside the records. Only the reader of <c>p:grpSpPr</c> calls it, after it set the members.</summary>
    /// <param name="details">The details.</param>
    /// <remarks>Part of the mapping of <c>p:grpSpPr</c> (ECMA-376 Part 1).</remarks>
    internal void SetReadDetails(ShapeFormatReadDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        _ = ModelProperty.Set(this, ref _details, details);
    }

    /// <summary>Makes this formatting the copy of another one, as one mutation, for the clone of a group; see <see cref="ShapeFormat.CopyStateFrom"/>.</summary>
    /// <param name="source">The formatting to copy; copying itself changes nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>p:grpSpPr</c> (ECMA-376 Part 1).</remarks>
    internal void CopyStateFrom(GroupFormat source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ReferenceEquals(source, this))
        {
            return;
        }

        using var batch = ChangeBatch.Begin(this);
        _ = ModelProperty.Set(this, ref _fill, source._fill);
        _ = ModelProperty.Set(this, ref _effects, source._effects);
        _ = ModelProperty.Set(this, ref _scene3D, source._scene3D);
        _ = ModelProperty.Set(this, ref _details, source._details);
        ShapeFormat.CopyPreserved(source, this);
    }

    /// <summary>Gives the detached copy of a formatting the images of another presentation; see <see cref="ShapeFormat.MapImages"/>.</summary>
    /// <param name="mapFill">Gives the fill with the images of the other presentation.</param>
    /// <param name="mapEffects">Gives the effects with the images of the other presentation.</param>
    /// <remarks>Part of the mapping of <c>p:grpSpPr</c> (ECMA-376 Part 1).</remarks>
    internal void MapImages(Func<Fill, Fill> mapFill, Func<EffectProperties?, EffectProperties?> mapEffects)
    {
        _fill = _fill is null ? null : mapFill(_fill);
        _effects = mapEffects(_effects);
    }

    /// <summary>
    /// Returns the formatting of <paramref name="owner"/> held in <paramref name="slot"/>, creating and attaching it the first time;
    /// the first read from several threads at once yields one instance.
    /// </summary>
    /// <param name="owner">The group that owns the formatting.</param>
    /// <param name="slot">The field of <paramref name="owner"/> that holds it, <see langword="null"/> until it is first needed.</param>
    /// <returns>The formatting, never <see langword="null"/>.</returns>
    /// <remarks>Part of the mapping of <c>p:grpSpPr</c> (ECMA-376 Part 1).</remarks>
    internal static GroupFormat GetOrCreate(GroupShape owner, ref GroupFormat? slot)
    {
        GroupFormat? existing = Volatile.Read(ref slot);
        if (existing is not null)
        {
            return existing;
        }

        var created = new GroupFormat();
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
