// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using PowerSharp.AgentInterface;

namespace PowerSharp.Diffing;

/// <summary>
/// One difference between two decks (spec 40 FR-ENH-001): what happened (<see cref="Kind"/>), to which kind of element
/// (<see cref="ElementKind"/>), where the element is in each deck (<see cref="BeforeRef"/>, <see cref="AfterRef"/>) and, for a changed
/// value, which property (<see cref="PropertyPath"/>) went from <see cref="BeforeValue"/> to <see cref="AfterValue"/>.
/// </summary>
/// <remarks>
/// <para>
/// A change is immutable and validated when it is created. The shape of each kind is fixed:
/// <see cref="DiffChangeKind.Added"/> has an after ref and no before ref or before value; <see cref="DiffChangeKind.Removed"/> has a before ref
/// and no after ref or after value; <see cref="DiffChangeKind.Moved"/> and <see cref="DiffChangeKind.Changed"/> have both refs;
/// <see cref="DiffChangeKind.Changed"/> also has a property path and both values (the JSON value <c>null</c> stands for "not set"). A value
/// that an added or removed element carries is optional, for example the text of an added paragraph.
/// </para>
/// <para>
/// The refs address the element in its own deck (spec 38 section 4), so a before ref is resolved against the before deck and an after ref
/// against the after deck. The property path names the changed property inside the element, with <c>/</c> between the levels
/// (for example <c>fill/color</c> or <c>size</c>); its vocabulary belongs to the detectors that emit it. The values are copies that do not
/// depend on the <see cref="JsonDocument"/> they were taken from, so the caller may dispose that document.
/// </para>
/// <para>
/// Two changes are equal when all members are equal; the JSON values compare by value (object members in any order, numbers by value).
/// </para>
/// </remarks>
public sealed class DiffChange : IEquatable<DiffChange>
{
    /// <summary>Creates a change.</summary>
    /// <param name="kind">What happened to the element.</param>
    /// <param name="elementKind">The kind of the element.</param>
    /// <param name="beforeRef">The ref of the element in the before deck, or <see langword="null"/> for an added element.</param>
    /// <param name="afterRef">The ref of the element in the after deck, or <see langword="null"/> for a removed element.</param>
    /// <param name="propertyPath">The path of the changed property, or <see langword="null"/> when the change is about the whole element.</param>
    /// <param name="beforeValue">The value in the before deck, or <see langword="null"/> when there is none.</param>
    /// <param name="afterValue">The value in the after deck, or <see langword="null"/> when there is none.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> or <paramref name="elementKind"/> is not a defined member.</exception>
    /// <exception cref="ArgumentException">
    /// The refs, path or values do not fit <paramref name="kind"/> (see the remarks of the type), the path is empty or only whitespace, or a
    /// value is a <see langword="default"/> <see cref="JsonElement"/>.
    /// </exception>
    public DiffChange(
        DiffChangeKind kind,
        DiffElementKind elementKind,
        ElementRef? beforeRef,
        ElementRef? afterRef,
        string? propertyPath = null,
        JsonElement? beforeValue = null,
        JsonElement? afterValue = null)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The value is not a member of DiffChangeKind.");
        }

        if (!Enum.IsDefined(elementKind))
        {
            throw new ArgumentOutOfRangeException(nameof(elementKind), elementKind, "The value is not a member of DiffElementKind.");
        }

        if (propertyPath is not null && string.IsNullOrWhiteSpace(propertyPath))
        {
            throw new ArgumentException("The property path must not be empty or whitespace; use null for a change of the whole element.", nameof(propertyPath));
        }

        CheckValue(beforeValue, nameof(beforeValue));
        CheckValue(afterValue, nameof(afterValue));
        CheckShape(kind, beforeRef, afterRef, propertyPath, beforeValue, afterValue);

        Kind = kind;
        ElementKind = elementKind;
        BeforeRef = beforeRef;
        AfterRef = afterRef;
        PropertyPath = propertyPath;
        BeforeValue = beforeValue?.Clone();
        AfterValue = afterValue?.Clone();
    }

    /// <summary>Gets what happened to the element.</summary>
    public DiffChangeKind Kind { get; }

    /// <summary>Gets the kind of the element.</summary>
    public DiffElementKind ElementKind { get; }

    /// <summary>Gets the ref of the element in the before deck; <see langword="null"/> for an added element.</summary>
    public ElementRef? BeforeRef { get; }

    /// <summary>Gets the ref of the element in the after deck; <see langword="null"/> for a removed element.</summary>
    public ElementRef? AfterRef { get; }

    /// <summary>Gets the path of the changed property inside the element; <see langword="null"/> when the change is about the whole element.</summary>
    public string? PropertyPath { get; }

    /// <summary>Gets the value in the before deck; <see langword="null"/> when there is none. A JSON <c>null</c> is a value: "not set".</summary>
    public JsonElement? BeforeValue { get; }

    /// <summary>Gets the value in the after deck; <see langword="null"/> when there is none. A JSON <c>null</c> is a value: "not set".</summary>
    public JsonElement? AfterValue { get; }

    /// <summary>Creates the change of an element that exists only in the after deck.</summary>
    /// <param name="elementKind">The kind of the element.</param>
    /// <param name="afterRef">The ref of the element in the after deck.</param>
    /// <param name="afterValue">A value that describes the element, or <see langword="null"/>.</param>
    /// <returns>The change.</returns>
    public static DiffChange Added(DiffElementKind elementKind, ElementRef afterRef, JsonElement? afterValue = null)
    {
        return new DiffChange(DiffChangeKind.Added, elementKind, null, afterRef, null, null, afterValue);
    }

    /// <summary>Creates the change of an element that exists only in the before deck.</summary>
    /// <param name="elementKind">The kind of the element.</param>
    /// <param name="beforeRef">The ref of the element in the before deck.</param>
    /// <param name="beforeValue">A value that describes the element, or <see langword="null"/>.</param>
    /// <returns>The change.</returns>
    public static DiffChange Removed(DiffElementKind elementKind, ElementRef beforeRef, JsonElement? beforeValue = null)
    {
        return new DiffChange(DiffChangeKind.Removed, elementKind, beforeRef, null, null, beforeValue, null);
    }

    /// <summary>Creates the change of an element that has another position in the after deck.</summary>
    /// <param name="elementKind">The kind of the element.</param>
    /// <param name="beforeRef">The ref of the element in the before deck.</param>
    /// <param name="afterRef">The ref of the element in the after deck.</param>
    /// <param name="beforeValue">The position in the before deck (for example the index), or <see langword="null"/>.</param>
    /// <param name="afterValue">The position in the after deck, or <see langword="null"/>.</param>
    /// <returns>The change.</returns>
    public static DiffChange Moved(DiffElementKind elementKind, ElementRef beforeRef, ElementRef afterRef, JsonElement? beforeValue = null, JsonElement? afterValue = null)
    {
        return new DiffChange(DiffChangeKind.Moved, elementKind, beforeRef, afterRef, null, beforeValue, afterValue);
    }

    /// <summary>Creates the change of one property of an element that exists in both decks.</summary>
    /// <param name="elementKind">The kind of the element.</param>
    /// <param name="beforeRef">The ref of the element in the before deck.</param>
    /// <param name="afterRef">The ref of the element in the after deck.</param>
    /// <param name="propertyPath">The path of the property.</param>
    /// <param name="beforeValue">The value in the before deck; use a JSON <c>null</c> for "not set".</param>
    /// <param name="afterValue">The value in the after deck; use a JSON <c>null</c> for "not set".</param>
    /// <returns>The change.</returns>
    public static DiffChange Changed(DiffElementKind elementKind, ElementRef beforeRef, ElementRef afterRef, string propertyPath, JsonElement beforeValue, JsonElement afterValue)
    {
        return new DiffChange(DiffChangeKind.Changed, elementKind, beforeRef, afterRef, propertyPath, beforeValue, afterValue);
    }

    /// <summary>Tells whether two changes are equal.</summary>
    /// <param name="left">The left change, or <see langword="null"/>.</param>
    /// <param name="right">The right change, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or all members are equal.</returns>
    public static bool operator ==(DiffChange? left, DiffChange? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two changes differ.</summary>
    /// <param name="left">The left change, or <see langword="null"/>.</param>
    /// <param name="right">The right change, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when they are not equal.</returns>
    public static bool operator !=(DiffChange? left, DiffChange? right)
    {
        return !(left == right);
    }

    /// <summary>Tells whether this change equals another: every member is equal and the JSON values have the same value.</summary>
    /// <param name="other">The other change, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public bool Equals([NotNullWhen(true)] DiffChange? other)
    {
        return other is not null
            && (ReferenceEquals(this, other)
                || (Kind == other.Kind
                    && ElementKind == other.ElementKind
                    && BeforeRef == other.BeforeRef
                    && AfterRef == other.AfterRef
                    && string.Equals(PropertyPath, other.PropertyPath, StringComparison.Ordinal)
                    && ValuesEqual(BeforeValue, other.BeforeValue)
                    && ValuesEqual(AfterValue, other.AfterValue)));
    }

    /// <inheritdoc/>
    public override bool Equals([NotNullWhen(true)] object? obj)
    {
        return Equals(obj as DiffChange);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(
            Kind,
            ElementKind,
            BeforeRef,
            AfterRef,
            PropertyPath is null ? 0 : string.GetHashCode(PropertyPath, StringComparison.Ordinal),
            BeforeValue is JsonElement before ? DiffJsonEquality.GetHashCode(before) : 0,
            AfterValue is JsonElement after ? DiffJsonEquality.GetHashCode(after) : 0);
    }

    /// <summary>Returns a short description for logs and test output, for example <c>Changed Shape slide:257/shape:4 text</c>.</summary>
    /// <returns>The text: the kind, the element kind, the refs and the property path.</returns>
    public override string ToString()
    {
        string refs = Kind switch
        {
            DiffChangeKind.Added => AfterRef!.ToString(),
            DiffChangeKind.Removed => BeforeRef!.ToString(),
            _ => BeforeRef == AfterRef ? AfterRef!.ToString() : BeforeRef + " -> " + AfterRef,
        };

        return PropertyPath is null
            ? Kind + " " + ElementKind + " " + refs
            : Kind + " " + ElementKind + " " + refs + " " + PropertyPath;
    }

    private static bool ValuesEqual(JsonElement? left, JsonElement? right)
    {
        return left is JsonElement a
            ? right is JsonElement b && DiffJsonEquality.ValueEquals(a, b)
            : right is null;
    }

    private static void CheckValue(JsonElement? value, string parameterName)
    {
        if (value is { ValueKind: JsonValueKind.Undefined })
        {
            throw new ArgumentException("The value is a default JsonElement; use null for no value or a JSON null for \"not set\".", parameterName);
        }
    }

    private static void CheckShape(
        DiffChangeKind kind,
        ElementRef? beforeRef,
        ElementRef? afterRef,
        string? propertyPath,
        JsonElement? beforeValue,
        JsonElement? afterValue)
    {
        switch (kind)
        {
            case DiffChangeKind.Added:
                Require(afterRef is not null, "An added change needs an after ref.", nameof(afterRef));
                Require(beforeRef is null, "An added change has no before ref.", nameof(beforeRef));
                Require(beforeValue is null, "An added change has no before value.", nameof(beforeValue));
                break;

            case DiffChangeKind.Removed:
                Require(beforeRef is not null, "A removed change needs a before ref.", nameof(beforeRef));
                Require(afterRef is null, "A removed change has no after ref.", nameof(afterRef));
                Require(afterValue is null, "A removed change has no after value.", nameof(afterValue));
                break;

            case DiffChangeKind.Moved:
                Require(beforeRef is not null, "A moved change needs a before ref.", nameof(beforeRef));
                Require(afterRef is not null, "A moved change needs an after ref.", nameof(afterRef));
                Require(propertyPath is null, "A moved change is about the whole element and has no property path.", nameof(propertyPath));
                break;

            default:
                Require(beforeRef is not null, "A changed change needs a before ref.", nameof(beforeRef));
                Require(afterRef is not null, "A changed change needs an after ref.", nameof(afterRef));
                Require(propertyPath is not null, "A changed change needs a property path.", nameof(propertyPath));
                Require(beforeValue is not null, "A changed change needs a before value; use a JSON null for \"not set\".", nameof(beforeValue));
                Require(afterValue is not null, "A changed change needs an after value; use a JSON null for \"not set\".", nameof(afterValue));
                break;
        }
    }

    private static void Require(bool condition, string message, string parameterName)
    {
        if (!condition)
        {
            throw new ArgumentException(message, parameterName);
        }
    }
}
