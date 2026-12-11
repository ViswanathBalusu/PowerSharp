// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Vba.Modules;

/// <summary>
/// Decides the kind of a module from its <c>MODULETYPE</c> record and the module lists of the <c>PROJECT</c> stream (FR-VBA-024,
/// SR-VBA-003).
/// </summary>
/// <remarks>
/// <para>
/// The rules, in order:
/// </para>
/// <list type="number">
/// <item><description>A module listed under <c>Document=</c> is a document module, whatever its type record says.</description></item>
/// <item><description>A module listed under <c>BaseClass=</c> that has a designer storage is a designer module.</description></item>
/// <item><description><c>MODULETYPE</c> 0x21 (procedural) gives a standard module and 0x22 gives a class module. The lists of the
/// <c>PROJECT</c> stream (<c>Module=</c> and <c>Class=</c>) are text that hosts edit, the type record is part of the binary structure,
/// so when they disagree the type record decides.</description></item>
/// <item><description>A module without a type record (a damaged stream) is a class when the <c>PROJECT</c> stream lists it under
/// <c>Class=</c> or <c>BaseClass=</c>, and a standard module otherwise.</description></item>
/// </list>
/// <para>
/// A <c>BaseClass=</c> line without a designer storage is not a designer: the module has no form to preserve, so it reads as the class
/// its type record describes.
/// </para>
/// </remarks>
internal static class ModuleKindResolver
{
    /// <summary><c>MODULETYPE</c> of a procedural (standard) module.</summary>
    internal const ushort ProceduralModuleType = 0x0021;

    /// <summary><c>MODULETYPE</c> of a document, class or designer module.</summary>
    internal const ushort ClassModuleType = 0x0022;

    /// <summary>Resolves the kind of a module.</summary>
    /// <param name="name">The module name.</param>
    /// <param name="moduleType">The id of the <c>MODULETYPE</c> record (<see cref="ProceduralModuleType"/> or <see cref="ClassModuleType"/>), or <see langword="null"/> when the module has none.</param>
    /// <param name="declarations">The module lists of the <c>PROJECT</c> stream.</param>
    /// <param name="hasDesignerStorage">Whether the project has a designer storage for the module.</param>
    /// <returns>The kind of the module.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="declarations"/> is <see langword="null"/>.</exception>
    internal static VbaModuleKind Resolve(string name, ushort? moduleType, ProjectModuleDeclarations declarations, bool hasDesignerStorage)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(declarations);

        if (declarations.IsDocument(name))
        {
            return VbaModuleKind.Document;
        }

        if (hasDesignerStorage && declarations.IsBaseClass(name))
        {
            return VbaModuleKind.Designer;
        }

        return moduleType switch
        {
            ProceduralModuleType => VbaModuleKind.Standard,
            ClassModuleType => VbaModuleKind.Class,
            _ => declarations.IsClass(name) || declarations.IsBaseClass(name) ? VbaModuleKind.Class : VbaModuleKind.Standard,
        };
    }
}
