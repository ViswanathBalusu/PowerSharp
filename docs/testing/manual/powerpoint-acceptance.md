# PowerPoint acceptance run

Checks that PowerPoint opens what PowerSharp writes without a repair (TR-PPTX-003, TR-PPTX-009; T21.16.03). PowerPoint is scripted, so the run is a
tool and a script; it needs Windows with PowerPoint installed.

## Procedure

1. Fetch the corpus: `dotnet run --project tools/corpus -- fetch`, or use a cache that is already there.
2. Prepare the files, outside the repository:

   ```bash
   dotnet run tools/PowerPointCheck/PowerPointCheck.cs -- --out <folder> --input <deck with embedded fonts>
   ```

   For each cached corpus file of the PPTX family that is neither hostile nor malformed, and each `--input` deck, the folder gets the input, the round
   trip that copies unchanged parts, the round trip that writes every part, the Strict output, the flat XML output and, for a deck with embedded
   fonts, the deck without the first of them. The corpus has no deck with embedded fonts, so make one in PowerPoint (save with "Embed fonts in the
   file") and pass it with `--input`. A damaged deck is added as a negative control.
3. Check them:

   ```powershell
   $app = New-Object -ComObject PowerPoint.Application
   ./tools/PowerPointCheck/Check-PowerPoint.ps1 $app <folder> <report.tsv>
   ```

   Each file is opened read-only with `OpenAndRepair` off, so a file that PowerPoint would have to repair is refused. The run passes when every file
   opens with its number of slides and the damaged control is refused. A deck that PowerPoint refuses as it is (`input-refused`) says nothing about the
   outputs made of it. Never commit the folder.
4. Record the run below: date, PowerPoint version and build, numbers and every exception.

## Runs

### 2026-12-22, PowerPoint 16.0 build 20625 (32-bit, Office Home & Business 2019 retail)

62 corpus decks and one deck with embedded Georgia and Consolas; 317 files. Every file opened with its number of slides, the damaged control was
refused, and the outputs of the deck without one embedded font opened. Exceptions: PowerPoint refuses `team-authored/placeholder-patched-cameo` and
`team-authored/placeholder-patched-layout-header-slide-image` as they are (hand-patched decks, see their manifest notes), and so all outputs of them.

The first run found two writer defects, both fixed before the run recorded here:

- The Strict output of a deck with an OLE object had the graphic-data URI `http://purl.oclc.org/ooxml/presentationml/ole`; PowerPoint writes
  `http://purl.oclc.org/ooxml/officeDocument/oleObject` and refuses the other.
- The flat XML output of a template, show or macro-enabled deck kept that content type; PowerPoint writes only the presentation content type there and
  refuses the others ("its file extension has changed").

Not covered: Microsoft 365 and other PowerPoint versions, PowerPoint for Mac and the web, and LibreOffice (TR-PPTX-013).
