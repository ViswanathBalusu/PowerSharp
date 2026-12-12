// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Opc;

public sealed partial class OpcPackage
{
    // Opens an archive whose directory the caller has scanned already, so that the inspector decides between an OPC package and another ZIP
    // archive from the directory and then opens the package without scanning it a second time (FR-PKG-461).
    internal static OpcPackage OpenScanned(Stream seekableSource, ZipDirectory directory, PackageReadOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(seekableSource);
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        options.Validate();
        return Load(new ZipReader(seekableSource, directory, scope), options, scope);
    }
}
