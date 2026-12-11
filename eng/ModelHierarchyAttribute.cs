// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// Marks a public class as an intended, non-sealed hierarchy base (API3 of spec 01 section 12). Model types are sealed
/// classes; a base such as <c>Shape</c> or <c>VbaModule</c> whose concrete kinds are sealed subclasses opts in with this
/// attribute. The analyzer rule PSR001 (<c>tools/PowerSharp.Analyzers</c>) reports a public class that is neither sealed
/// nor marked. The attribute is a build-time marker with no runtime behaviour: it is matched by name, applies to the
/// class itself and is not inherited, so every non-sealed class of a hierarchy is marked.
/// </summary>
/// <remarks>
/// This file is compiled into every library project of src/ by the root <c>Directory.Build.props</c> as an
/// <c>internal</c> type, so no assembly exposes it and no assembly needs a reference to another to use it.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
internal sealed class ModelHierarchyAttribute : Attribute
{
}
