// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Vba;

/// <summary>A standard (procedural) module, <see cref="VbaModuleKind.Standard"/>.</summary>
public sealed class VbaStandardModule : VbaModule
{
    internal VbaStandardModule(string name, string sourceCode)
        : base(name, VbaModuleKind.Standard, sourceCode)
    {
    }
}
