# powersharp-reference-render

Makes the truth baselines of the visual harness with PowerPoint, and checks that PowerPoint opens the output of PowerSharp without a repair (spec 36 sections 4.8 and 6.9, FR-TST-097, FR-TST-170 to FR-TST-176). The library never starts a process; this tool does, and needs an installed and activated PowerPoint.

```bash
dotnet run --project tools/reference-render -c Release -- render --query "feature:charts-axes" --dry-run
```

lists the files that would be opened and why others are left out, and does not start PowerPoint. Without `--dry-run` it renders them. `help` lists the commands and options.

## What it does with PowerPoint

- It opens a write-protected copy of a corpus file, exports its slides as PNG files of 1920 pixels width, and closes it without saving. All files go through one PowerPoint.
- It stops when a presentation is open that it did not open, and touches none but its own.
- It answers no dialog, of PowerPoint or of the operating system, and changes no permission. A person does that.
- A file that takes more than 120 seconds is a reference failure.
- Hostile and malformed files, files that need a password, files whose license does not allow to share a picture of them, and files that the manifest expects to be repaired are left out.

## Where the pictures go

By default everything goes to `artifacts/reference/<platform>`, which Git ignores: the reports, the manifests and the pictures. `--record` writes the entries to `corpus/baselines` and the pictures to `corpus/.cache` instead. `--store <dir>` also copies the pictures to a corpus store; without it nothing leaves the computer.

A picture is stored with its pixels only. The files that PowerPoint writes can name the account, so never commit one, nor the `work` folder.

## Windows and macOS

| | Windows | macOS |
|---|---|---|
| Control | COM, through `WindowsSession.ps1` in Windows PowerShell | AppleScript, through `osascript` |
| Read-only | `Presentations.Open2007` with `ReadOnly` | the copy is write-protected, and the report says when PowerPoint did not honor it |
| File that needs a repair | PowerPoint refuses it | PowerPoint asks; the run ends after the time limit and a person has to look |
| Width | PowerPoint exports the width asked for | the scripting dictionary has no width; pictures of another width are refused |
| Notes pages | exported | not available |
| Handouts | only as PDF, so not available | not available |
| Formats | PPTX, PPTM, POTX, POTM, PPSX, PPSM, PPT | PPTX and PPT |
| After a hang | ends its own PowerPoint and starts another | the run ends (exit code 3) |

The two draw the same slide differently. Every entry therefore names the platform, a page can have a baseline of each, and the visual harness compares with one platform only: Windows, unless `VisualHarnessOptions.TruthPlatform` says otherwise. The thresholds of FR-TST-144 are for Windows.

On macOS the owner of the computer must allow the program that starts the tool to control PowerPoint (System Settings, Privacy & Security, Automation). When PowerPoint may not write to the output folder, it asks for access; the tool waits for its time and ends.

## A new build of PowerPoint

```bash
dotnet run --project tools/reference-render -c Release -- regenerate --record
```

does nothing while the build is that of the baselines. Otherwise it renders every file with truth baselines of the platform again and writes `truth-changes.md` and `truth-changes.json`: the pages that PowerPoint changed, with the old and new picture. Commit the manifest alone, with the summary in the pull request, before any change of the renderer: a page that then differs from PowerPoint more than before differs because PowerPoint changed (FR-TST-173).

## The open check

`tests/PowerSharp.Conformance/RoundTrip/PowerPointOpenCheckTests.cs` writes the round-trip outputs and a damaged control file, runs `open-check`, and fails for each output that PowerPoint does not open as it is:

```powershell
$env:POWERSHARP_REFERENCE_RENDER = "$PWD\tools\reference-render\bin\Release\net10.0\powersharp-reference-render.dll"
dotnet test --project tests/PowerSharp.Conformance -c Release --filter "FullyQualifiedName~RoundTrip.PowerPointOpenCheckTests"
```

The nightly job `powerpoint` does that on the reference runner. [eng/reference-runner](../../eng/reference-runner/README.md) prepares one.
