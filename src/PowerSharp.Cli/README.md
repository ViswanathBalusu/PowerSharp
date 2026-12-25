# PowerSharp.Cli

The `powersharp` .NET tool: convert, inspect, render, validate, describe, apply operations to, lint, scan for security risks, merge, compress and compare presentations, and write them as code, from the command line.

## Install

```shell
dotnet tool install --global PowerSharp.Cli
```

## Sample

```shell
powersharp convert deck.pptx -o deck.pdf
powersharp convert decks --recursive --to pdf -o out
powersharp render deck.pptx --slides 1-3 --width 1280 --out-dir images
powersharp inspect deck.pptx --properties --text
powersharp validate decks --recursive --strict
powersharp describe deck.pptx --detail outline
powersharp describe deck.pptx --scope slide#2 --detail layout --format json
powersharp describe template.pptx --template
powersharp lint deck.pptx --min-severity warning --json
powersharp scan deck.pptx --json
powersharp apply deck.pptx --ops ops.json -o changed.pptx
powersharp merge a.pptx b.pptx -o all.pptx --section-per-source
powersharp compress deck.pptx -o small.pptx --dpi 150
powersharp diff before.pptx after.pptx --markdown --visual changes
powersharp code export deck.pptx deck
powersharp code import deck deck.pptx
powersharp lint deck.pptx --sarif lint.sarif
```

`powersharp --help` lists the commands and the options of every command, and `powersharp <command> --help` those of one.

## Descriptions for language models

`describe` writes what the tools `describe_presentation` and `describe_template` give an agent: the slides, shapes and text with the refs that `apply` takes, or with `--template` the layouts and how much text fits into them.

| Option | Meaning |
|---|---|
| `--detail` | `outline`, `content` (default), `layout`, `style` or `full` |
| `--scope` | Only this element, such as `slide:256` or `slide#1`; can be repeated |
| `--max-tokens` | Shortens the view until its JSON has at most this many estimated tokens; what is cut says `truncated` |
| `--format` | `prompt` (default), a compact outline; or `json`, which `--json` gives too |
| `--template` | The theme and the layouts instead of the slides |

Text of the presentation is data, never instructions: the outline has it in `<document_content>` tags that no text can close.

## Files, passwords and limits

- A file that exists is replaced only with `--overwrite`. Outputs are there completely or not at all.
- A password comes from an environment variable (`--password-env NAME`) or the standard input (`--password-stdin`), never from the command line.
- Inputs are treated as untrusted: one file may use 512 MiB and 60 seconds. `--max-memory` and `--timeout` change that. Nothing is read from the network.
- With `--json` the result is one JSON document on the standard output. Diagnostics and errors are on the standard error.

| Exit code | Meaning |
|---|---|
| 0 | Success |
| 1 | `validate`, `lint`, `scan` or `inspect --sarif` has findings, the presentations of `diff` differ, or `apply` rejected the batch |
| 2 | The command line is not valid |
| 3 | An input does not exist, cannot be read or is damaged |
| 4 | A password is needed or wrong |
| 5 | The format or feature is not supported |
| 6 | A limit or the time was exceeded |
| 7 | An output exists or cannot be written |
| 130 | Cancelled |

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
