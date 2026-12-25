# PowerSharp.Packaging

ZIP and Open Packaging Conventions (OPC) packages, OLE compound files, markup compatibility processing and safe XML readers and writers.

> **Status: pre-release.** The API can still change before 1.0.

What it can do today:

- Detect the format of a file from its content.
- Read, change and write OPC packages and compound files, with limits against hostile input.
- Write ZIP files whose bytes are the same for the same input.
- Process markup compatibility, and read and write flat OPC XML.

## Install

```shell
dotnet add package PowerSharp.Packaging
```

To open and edit presentations, install `PowerSharp`. To only convert a file, install `PowerSharp.Conversion`. To get all the libraries with one reference, install `PowerSharp.All`.

## Sample

```csharp
using PowerSharp.Packaging.Detection;

using var file = File.OpenRead("unknown.bin");
DetectionResult detected = FormatDetector.Detect(file, "unknown.bin");
Console.WriteLine($"{detected.Format}, encrypted: {detected.IsEncrypted}");
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
