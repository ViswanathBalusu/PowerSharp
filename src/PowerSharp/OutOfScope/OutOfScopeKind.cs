// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.OutOfScope;

/// <summary>The kind of an out-of-scope register item (the <c>kind</c> member of <c>docs/out-of-scope/register.json</c>).</summary>
internal enum OutOfScopeKind
{
    /// <summary>A file format.</summary>
    Format,

    /// <summary>A feature of a supported format or of the object model.</summary>
    Feature,

    /// <summary>A public API of the product PowerSharp is migrated from.</summary>
    Api,

    /// <summary>A resource such as a project template.</summary>
    Resource,

    /// <summary>A non-goal of the product.</summary>
    NonGoal,
}
