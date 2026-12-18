// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
/// The effects and the scene 3D of spec 10 section 3.3 arrive with the stories that define their records (S10.04 and S10.07).
/// Content of <c>p:grpSpPr</c> that the model does not understand, such as the <c>a14:isCanvas</c> extension until chapter 09 maps
/// it, is kept in <see cref="ModelNode.Preserved"/> in the order of the file (SR-FMT-111).
/// </para>
/// </remarks>
public sealed class GroupFormat : ModelNode
{
    private Fill? _fill;

    /// <summary>Initializes formatting that declares nothing. The group that owns it creates it.</summary>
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
        set => ModelProperty.Set(this, ref _fill, value);
    }

    /// <summary>Gets a value indicating whether the group declares no formatting and keeps no preserved content, so a writer can omit the formatting of <c>p:grpSpPr</c>.</summary>
    internal bool IsEmpty => _fill is null && !HasPreserved;

    /// <inheritdoc/>
    internal override string DiagnosticName => Parent is { } owner ? "the formatting of " + owner.DiagnosticName : nameof(GroupFormat);

    /// <summary>
    /// Returns the formatting of <paramref name="owner"/> held in <paramref name="slot"/>, creating and attaching it the first time;
    /// the first read from several threads at once yields one instance.
    /// </summary>
    /// <param name="owner">The group that owns the formatting.</param>
    /// <param name="slot">The field of <paramref name="owner"/> that holds it, <see langword="null"/> until it is first needed.</param>
    /// <returns>The formatting, never <see langword="null"/>.</returns>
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
}
