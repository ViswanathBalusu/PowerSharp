// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Threading;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Packaging.Opc;

public sealed partial class OpcPackage
{
    // 0: not detected yet; otherwise the class plus one.
    private int _conformanceState;

    /// <summary>
    /// Gets the conformance class of the package (ECMA-376-1:2016 clause 2, FR-PKG-300): Strict when the root element of the main document part
    /// is in a Strict namespace or carries <c>conformance="strict"</c>, Transitional otherwise (packages of the 1st edition included, FR-PKG-308).
    /// </summary>
    /// <remarks>
    /// The class is detected on the first access, which reads the start tag of the root element of the main part, and kept from then on; opening
    /// the package reads no part content (FR-PKG-188). When the main part is missing or is not well-formed XML, the type of the main document
    /// relationship decides (see <see cref="ConformanceDetector"/>). When the package was disposed or its operation has ended before the first
    /// access, the part cannot be read, and the type of the relationship decides without being kept.
    /// </remarks>
    /// <exception cref="ResourceLimitExceededException">The main part exceeds an XML limit (PS0511).</exception>
    public ConformanceClass Conformance
    {
        get
        {
            int state = Volatile.Read(ref _conformanceState);
            if (state != 0)
            {
                return (ConformanceClass)(state - 1);
            }

            lock (_gate)
            {
                if (_conformanceState == 0)
                {
                    if (Volatile.Read(ref _disposed) != 0 || _scope.IsClosed)
                    {
                        return ConformanceDetector.DetectFromRelationships(Relationships);
                    }

                    ConformanceClass detected = ConformanceDetector.Detect(Relationships, OpenPartOrNull, _scope);
                    Volatile.Write(ref _conformanceState, (int)detected + 1);
                }

                return (ConformanceClass)(_conformanceState - 1);
            }
        }
    }

    /// <summary>
    /// Gets the value syntax that readers of this package pass to the value codecs of chapter 04 (FR-PKG-303): the one that
    /// <see cref="Conformance"/> selects.
    /// </summary>
    /// <exception cref="ResourceLimitExceededException">The main part exceeds an XML limit (PS0511).</exception>
    public OoxmlValueSyntax ValueSyntax => ConformanceDetector.GetValueSyntax(Conformance);

    private Stream? OpenPartOrNull(PartName name)
    {
        return GetPart(name)?.OpenRead();
    }
}
