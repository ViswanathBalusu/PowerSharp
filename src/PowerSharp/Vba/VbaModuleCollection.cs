// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;

namespace PowerSharp.Vba;

/// <summary>
/// The modules of a <see cref="VbaProject"/>: a read-only list with explicit, typed mutation methods (API4).
/// Document and designer modules come from the loaded project; callers can add standard and class modules.
/// </summary>
public sealed class VbaModuleCollection : IReadOnlyList<VbaModule>
{
    private readonly List<VbaModule> _modules = [];
    private readonly VbaProject _project;

    internal VbaModuleCollection(VbaProject project)
    {
        _project = project;
    }

    /// <summary>Gets the number of modules.</summary>
    public int Count => _modules.Count;

    /// <summary>Gets the module at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    public VbaModule this[int index] => _modules[index];

    /// <summary>
    /// Adds a standard module with the default attribute header <c>Attribute VB_Name = "name"</c> (FR-VBA-080).
    /// </summary>
    /// <param name="name">The module name: a VBA identifier of at most 31 characters, not a reserved word, and
    /// unique in the project when compared case-insensitively.</param>
    /// <returns>The new module.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is invalid or already used (FR-VBA-081).</exception>
    public VbaStandardModule AddStandardModule(string name)
    {
        PrepareNewModule(name);
        var module = new VbaStandardModule(name, "Attribute VB_Name = \"" + name + "\"\r\n");
        Attach(module);
        return module;
    }

    /// <summary>
    /// Adds a class module with the default attribute header: <c>VB_Name</c> and <c>VB_GlobalNameSpace</c>,
    /// <c>VB_Creatable</c>, <c>VB_PredeclaredId</c> and <c>VB_Exposed</c> all <c>False</c> (FR-VBA-080).
    /// </summary>
    /// <param name="name">The module name; the rules of <see cref="AddStandardModule"/> apply.</param>
    /// <returns>The new module.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is invalid or already used (FR-VBA-081).</exception>
    public VbaClassModule AddClassModule(string name)
    {
        PrepareNewModule(name);
        var module = new VbaClassModule(
            name,
            "Attribute VB_Name = \"" + name + "\"\r\n"
            + "Attribute VB_GlobalNameSpace = False\r\n"
            + "Attribute VB_Creatable = False\r\n"
            + "Attribute VB_PredeclaredId = False\r\n"
            + "Attribute VB_Exposed = False\r\n");
        Attach(module);
        return module;
    }

    /// <summary>Removes the module with the given name, compared case-insensitively.</summary>
    /// <param name="name">The module name.</param>
    /// <returns><see langword="true"/> when a module was removed; <see langword="false"/> when none has the name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The module is a document module, which cannot be removed (FR-VBA-082).</exception>
    public bool Remove(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        int index = IndexOf(name);
        if (index < 0)
        {
            return false;
        }

        VbaModule module = _modules[index];
        if (module.Kind == VbaModuleKind.Document)
        {
            throw new InvalidOperationException(
                "The document module '" + module.Name + "' is the code behind the presentation or a slide and cannot be removed.");
        }

        _modules.RemoveAt(index);
        module.Project = null;
        _project.MarkEdited();
        return true;
    }

    /// <summary>Finds the module with the given name, compared case-insensitively.</summary>
    /// <param name="name">The module name.</param>
    /// <returns>The module, or <see langword="null"/> when none has the name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public VbaModule? Find(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        int index = IndexOf(name);
        return index < 0 ? null : _modules[index];
    }

    /// <summary>Returns an enumerator over the modules in project order.</summary>
    /// <returns>The enumerator.</returns>
    public IEnumerator<VbaModule> GetEnumerator()
    {
        return _modules.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>Adds a module read from a stored project. It marks nothing as edited and applies no name rules.</summary>
    /// <param name="module">The module.</param>
    internal void AddLoaded(VbaModule module)
    {
        module.Project = _project;
        _modules.Add(module);
    }

    private int IndexOf(string name)
    {
        for (int i = 0; i < _modules.Count; i++)
        {
            if (string.Equals(_modules[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private void PrepareNewModule(string name)
    {
        VbaIdentifier.ThrowIfInvalid(name, nameof(name));
        if (IndexOf(name) >= 0)
        {
            throw new ArgumentException("A module named '" + name + "' already exists. Module names are compared case-insensitively.", nameof(name));
        }
    }

    private void Attach(VbaModule module)
    {
        module.Project = _project;
        _modules.Add(module);
        _project.MarkEdited();
    }
}
