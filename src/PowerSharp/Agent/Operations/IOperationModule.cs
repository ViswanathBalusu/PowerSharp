// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// A set of operations that an area contributes to the operations engine (spec 38 section 6.1, FR-AIX-130): the core package has one for
/// the generic operations, and each area package or importer has its own, which a host registers explicitly (spec 31 FR-IMP-470).
/// </summary>
/// <remarks>
/// <para>
/// Registration is explicit so that the engine needs no assembly scanning or other reflection and stays safe under NativeAOT and trimming
/// (NFR-AIX-003). A module lists one <see cref="OperationDescriptor"/> per operation; the registry combines modules, maps each
/// <see cref="OperationDescriptor.Name"/> to its type and rejects a name that two descriptors use.
/// </para>
/// <para>
/// An implementation is immutable: <see cref="Name"/> and <see cref="Operations"/> return the same values on every call, the descriptors in
/// a fixed order, so that the registry and the generated catalog are deterministic.
/// </para>
/// </remarks>
public interface IOperationModule
{
    /// <summary>Gets the module name, which errors about its registration quote, for example <c>PowerSharp.Tables</c>.</summary>
    string Name { get; }

    /// <summary>Gets the descriptors of the module's operations, in a fixed order.</summary>
    IReadOnlyList<OperationDescriptor> Operations { get; }
}
