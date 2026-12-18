# Golden PSDL files

Each `<scene>.psdl` is the binary form ([docs/formats/psdl.md](../../../docs/formats/psdl.md)) of the display list of the conformance scene of the same name in [tests/scenes](../../scenes/README.md), exactly as the managed encoder (`PsdlWriter.Write(list, output)` with the default options) writes it. They are the shared test input of the two implementations of the format (TR-DLS-001):

| Consumer | Where | How it uses the files |
|---|---|---|
| Managed encoder and decoder (E03) | `tests/PowerSharp.Graphics.Tests/Binary/GoldenFileTests.cs` | encodes every scene again and compares the bytes with the file; decodes every file and compares the debug text with the text of the scene |
| Native decoder (E26) | the Rust tests of `display_list_load` | **must read these same files** (do not copy them): decode each one and compare what the decoder reports with the scene text and with the rendering of the scene |
| Decoder fuzz target (T03.10.06) | `fuzz/PowerSharp.Fuzz/Targets/PsdlDecoderTarget.cs` | uses the files as seeds, read from this folder at run time |

The files are byte-exact: `.gitattributes` marks `*.psdl` as binary. The image handle of an image is its `ImageId` index (the default handle table), glyph-run info is included, and the minor version is the lowest one that holds the scene, so a scene that uses nothing new is a version 1.0 file.

## Regenerating

The files are written by one tool and by nothing else (TR-DLS-006). Tests never rewrite them, and there is no environment variable that does:

```bash
dotnet run tools/RegeneratePsdlGoldens/RegeneratePsdlGoldens.cs
dotnet run tools/RegeneratePsdlGoldens/RegeneratePsdlGoldens.cs -- --check
```

The first command writes every file that differs (and deletes a `*.psdl` file that no scene owns); the second changes nothing and exits with 1 when a file differs, is missing or is stale. A change that alters the encoder output (a new section, a new field, a new minor version, a changed rule of the format) makes `GoldenFileTests` fail until the tool has been run. Review the result like code: the format document says what every byte should be, so a changed byte is explained by a change of the document. Commit the files in the same change as the encoder.

## Scenes without a file

A scene that the encoder cannot write has no file, and the tool says so. Today every scene is encodable. The scenes that use a sweep gradient (kind 7 of `PAINTS`) or a composite operator other than source-over are files of minor version 1 (docs/formats/psdl.md section 11); they are the golden files of minor version 1 that section 11 requires, and every other file is of version 1.0.
