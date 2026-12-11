// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Vba;

/// <summary>The kind of a VBA module (spec 33 section 3.1).</summary>
public enum VbaModuleKind
{
    /// <summary>A standard (procedural) module.</summary>
    Standard = 0,

    /// <summary>A class module.</summary>
    Class = 1,

    /// <summary>A document module: the code behind the presentation or a slide.</summary>
    Document = 2,

    /// <summary>A designer module: the code behind a <c>UserForm</c>.</summary>
    Designer = 3,
}
