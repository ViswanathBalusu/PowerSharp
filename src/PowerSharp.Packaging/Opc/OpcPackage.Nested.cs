// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Packaging.Opc;

// Nested packages (spec 06 section 4.2, FR-PKG-037, FR-PKG-526): the package never opens one by itself; this part holds the nesting depth and the
// opener for the packages that its parts hold.
public sealed partial class OpcPackage
{
    /// <summary>
    /// Gets the nesting depth of the package: 0 for a package that was opened with <c>Open</c> and one more than its container for a package that a
    /// <see cref="NestedPackageOpener"/> opened (FR-PKG-526).
    /// </summary>
    public int NestingDepth { get; internal set; }

    /// <summary>
    /// Gets the opener for packages that the parts of this package hold (embedded presentations, OLE packages). Opening this package never opens
    /// them (FR-PKG-037); a caller asks the opener, which counts the nesting against <c>MaxEmbeddedPackageDepth</c>.
    /// </summary>
    public NestedPackageOpener NestedPackages => new(_scope, NestingDepth);
}
