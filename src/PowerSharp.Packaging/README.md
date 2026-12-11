# PowerSharp.Packaging

ZIP and Open Packaging Conventions packages, OLE compound files, markup compatibility processing and hardened XML factories.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M1; it follows chapter 06 (packaging: OPC, ZIP, CFB, MCE) of the PowerSharp specification. The sample below shows the planned entry point and does not compile yet.

## Install

```shell
dotnet add package PowerSharp.Packaging
```

## Sample

Planned API (arrives in milestone M1):

```csharp
using PowerSharp.Packaging.Opc;

using var package = OpcPackage.Create();
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
