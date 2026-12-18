// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
/// The members of spec 10 section 3.3 that this type does not have yet arrive with the stories that define their records: the line
/// (S10.02), the effects, the scene and the shape 3D (S10.04 and S10.07), the setter rules of T10.06.01, <c>GetEffective</c>
/// (S10.10), <c>CopyTo</c> and <c>Materialize</c> (S10.12).
/// </para>
/// <para>
/// Content of <c>p:spPr</c> that the model does not understand is kept in <see cref="ModelNode.Preserved"/> in the order of the
/// file: the extensions of <c>p:spPr/a:extLst</c> at the extension-list anchor, and unknown children and attributes at their own
/// anchors (SR-FMT-111). The Office hidden-formatting extensions are among them and are also exposed read-only through
/// <see cref="Hidden"/> (FR-FMT-004, SR-FMT-110).
/// </para>
/// </remarks>
public sealed class ShapeFormat : ModelNode
{
    private Fill? _fill;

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
        set => ModelProperty.Set(this, ref _fill, value);
    }

    /// <summary>
    /// Gets the hidden formatting that PowerPoint kept when the user switched a fill, line, effect or 3D setting off
    /// (<c>a14:hiddenFill</c>, <c>a14:hiddenLine</c>, <c>a14:hiddenEffects</c>, <c>a14:hiddenScene3d</c>, <c>a14:hiddenSp3d</c> in
    /// <c>p:spPr/a:extLst</c>, FR-FMT-004, SR-FMT-110), or <see langword="null"/> when the shape has none. It is a read-only
    /// view of the preserved extensions, which stay in <see cref="ModelNode.Preserved"/> with their URIs and their place in the list.
    /// </summary>
    public HiddenFormatting? Hidden => HiddenFormatting.Find(this);

    /// <summary>Gets a value indicating whether the shape declares no formatting and keeps no preserved content, so a writer can omit the formatting of <c>p:spPr</c>.</summary>
    internal bool IsEmpty => _fill is null && !HasPreserved;

    /// <inheritdoc/>
    internal override string DiagnosticName => Parent is { } owner ? "the formatting of " + owner.DiagnosticName : nameof(ShapeFormat);

    /// <summary>
    /// Returns the formatting of <paramref name="owner"/> held in <paramref name="slot"/>, creating and attaching it the first time.
    /// Shape kinds that own a <see cref="ShapeFormat"/> (auto shapes, connectors and, from chapter 14, picture frames) call this from
    /// their <c>Format</c> property; the first read from several threads at once yields one instance.
    /// </summary>
    /// <param name="owner">The shape that owns the formatting.</param>
    /// <param name="slot">The field of <paramref name="owner"/> that holds it, <see langword="null"/> until it is first needed.</param>
    /// <returns>The formatting, never <see langword="null"/>.</returns>
    internal static ShapeFormat GetOrCreate(Shape owner, ref ShapeFormat? slot)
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
}
