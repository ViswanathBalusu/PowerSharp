// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// A custom document property: a name, its identifier in the file and a typed <see cref="PropertyValue"/>
/// (<c>property</c> of the custom properties part, ECMA-376 Part 1 section 22.3, spec 07 section 3.7, FR-DOM-183, SR-DOM-064).
/// </summary>
/// <remarks>
/// <para>
/// The property is created by <see cref="CustomPropertyCollection.Set(string, PropertyValue)"/>, which also checks the name, and
/// it belongs to that collection until it is removed. The name and the identifier never change; to rename a property, remove it
/// and set the new name.
/// </para>
/// <para>
/// Assigning a value that equals the one the property holds changes nothing; any other assignment records one mutation. Equality
/// is that of <see cref="PropertyValue"/>, which compares decimals and dates by value, so the scale of a decimal is that of the
/// first value assigned.
/// </para>
/// </remarks>
public sealed class CustomProperty : ModelNode
{
    private PropertyValue _value;
    private string? _linkTarget;

    /// <summary>Initializes a detached property. The collection checks the name and chooses the identifier.</summary>
    /// <param name="name">The name, already checked.</param>
    /// <param name="value">The value.</param>
    /// <param name="pid">The identifier of the property in the file (<c>pid</c>).</param>
    internal CustomProperty(string name, PropertyValue value, int pid)
    {
        Name = name;
        _value = value;
        Pid = pid;
    }

    /// <summary>
    /// Gets the name of the property, which is unique in its collection when compared ordinally and ignoring case (FR-DOM-183).
    /// It is kept as written, with its own case.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the identifier of the property in the file (<c>property@pid</c>, SR-DOM-064). A property read from a file keeps the
    /// identifier it had; a new one gets one more than the largest identifier of the collection, and at least 2.
    /// </summary>
    public int Pid { get; }

    /// <summary>Gets or sets the value of the property (FR-DOM-184).</summary>
    public PropertyValue Value
    {
        get => _value;
        set => ModelProperty.Set(this, ref _value, value);
    }

    /// <summary>
    /// Gets or sets the name of the bookmark or range of the document that the value is linked to (<c>property@linkTarget</c>), or
    /// <see langword="null"/> when the property is not linked.
    /// </summary>
    public string? LinkTarget
    {
        get => _linkTarget;
        set => ModelProperty.Set(this, ref _linkTarget, value);
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "custom property '" + Name + "'";

    /// <summary>Creates a detached copy that has the same name, identifier, value and link target and keeps the same preserved content.</summary>
    /// <returns>The copy.</returns>
    internal CustomProperty Clone()
    {
        var copy = new CustomProperty(Name, _value, Pid) { _linkTarget = _linkTarget };
        DocumentProperties.CopyPreserved(this, copy);
        return copy;
    }
}
