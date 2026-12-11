// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;

namespace PowerSharp.Vba;

/// <summary>
/// The references of a <see cref="VbaProject"/>: a read-only list with explicit, typed mutation methods (API4).
/// </summary>
public sealed class VbaReferenceCollection : IReadOnlyList<VbaReference>
{
    private readonly List<VbaReference> _references = [];
    private readonly VbaProject _project;

    internal VbaReferenceCollection(VbaProject project)
    {
        _project = project;
    }

    /// <summary>Gets the number of references.</summary>
    public int Count => _references.Count;

    /// <summary>Gets the reference at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    public VbaReference this[int index] => _references[index];

    /// <summary>Adds a reference to a registered Automation type library (FR-VBA-083).</summary>
    /// <param name="name">The library name, for example <c>stdole</c>. It cannot be empty.</param>
    /// <param name="libId">The type library identifier, <c>*\G{guid}#major.minor#lcid#path#name</c>
    /// ([MS-OVBA] 2.1.1.8).</param>
    /// <returns>The new reference.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or contains NUL, or
    /// <paramref name="libId"/> is malformed.</exception>
    public VbaRegisteredReference AddRegistered(string name, string libId)
    {
        ValidateNewName(name);
        VbaRegisteredReference.ThrowIfMalformed(libId, nameof(libId));
        var reference = new VbaRegisteredReference(name, libId);
        Attach(reference);
        return reference;
    }

    /// <summary>Adds a reference to another VBA project (FR-VBA-083).</summary>
    /// <param name="name">The name of the referenced project: a VBA identifier.</param>
    /// <param name="libIdAbsolute">The absolute project identifier, for example <c>*\CC:\Docs\Other.pptm</c>
    /// ([MS-OVBA] 2.1.1.12).</param>
    /// <param name="libIdRelative">The project identifier relative to this project, for example <c>*\COther.pptm</c>.</param>
    /// <returns>The new reference.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a VBA identifier, or an identifier is malformed.</exception>
    public VbaProjectReference AddProject(string name, string libIdAbsolute, string libIdRelative)
    {
        VbaIdentifier.ThrowIfInvalid(name, nameof(name));
        VbaProjectReference.ThrowIfMalformed(libIdAbsolute, nameof(libIdAbsolute));
        VbaProjectReference.ThrowIfMalformed(libIdRelative, nameof(libIdRelative));
        var reference = new VbaProjectReference(name, libIdAbsolute, libIdRelative);
        Attach(reference);
        return reference;
    }

    /// <summary>Removes a reference of this collection.</summary>
    /// <param name="reference">The reference to remove, compared by identity.</param>
    /// <returns><see langword="true"/> when the reference was in the collection and was removed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    public bool Remove(VbaReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        int index = _references.FindIndex(item => ReferenceEquals(item, reference));
        if (index < 0)
        {
            return false;
        }

        _references.RemoveAt(index);
        reference.Project = null;
        _project.MarkEdited();
        return true;
    }

    /// <summary>Returns an enumerator over the references in project order.</summary>
    /// <returns>The enumerator.</returns>
    public IEnumerator<VbaReference> GetEnumerator()
    {
        return _references.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>Adds a reference read from a stored project. It marks nothing as edited and applies no rules.</summary>
    /// <param name="reference">The reference.</param>
    internal void AddLoaded(VbaReference reference)
    {
        reference.Project = _project;
        _references.Add(reference);
    }

    private static void ValidateNewName(string name)
    {
        VbaReference.ValidateName(name, nameof(name));
        if (name.Length == 0)
        {
            throw new ArgumentException("A new reference needs a name.", nameof(name));
        }
    }

    private void Attach(VbaReference reference)
    {
        reference.Project = _project;
        _references.Add(reference);
        _project.MarkEdited();
    }
}
