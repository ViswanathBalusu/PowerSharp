# The powersharp command line

The .NET tool `powersharp` (package `PowerSharp.Cli`) converts, inspects, renders, checks, edits and compares presentations. It does what [the conversion library](conversion.md) does, from a shell. It reads and writes files only; it opens no network connection and starts no program.

```shell
dotnet tool install --global PowerSharp.Cli
powersharp --help
powersharp convert --help
```

The examples below use the files `deck.pptx`, `before.pptx`, `after.pptx`, `a.pptx`, `b.pptx`, `design.pptx`, `ops.json`, `options.json`, `lint.json` and the folder `decks`. A test of the repository runs every one of them.

## Rules for every command

- Outputs appear completely or not at all. A file that exists is replaced only with `--overwrite`.
- A password of an input comes from an environment variable (`--password-env NAME`) or the first line of the standard input (`--password-stdin`), never from the command line.
- Inputs are untrusted: one file may use 512 MiB and 60 seconds (`--max-memory`, `--timeout`).
- With `--json` the result is one JSON document on the standard output. Diagnostics and errors go to the standard error.

## Options of every command

| Option | Meaning |
|---|---|
| `--json` | Write the result as JSON. |
| `-q, --quiet` | Write only errors and what the command is asked to print. |
| `-v, --verbose` | Write every diagnostic, not only warnings and errors. |
| `--overwrite` | Replace files that exist. |
| `--font-dir <dir>` | Use the fonts of a folder too; can be repeated. |
| `--no-system-fonts` | Do not use the fonts of the system. |
| `--password-env <VAR>` | Read the password from an environment variable. |
| `--password-stdin` | Read the password from the standard input. |
| `--max-memory <MiB>` | Most memory for the data of a file; 512 by default. |
| `--timeout <s>` | End the command after this time. |
| `--diagnostics <file>` | Write every diagnostic to a file, one JSON object per line. |
| `--renderer <name>` | `managed` or `native`. |
| `-h, --help` | Help of the program or of a command. |
| `--version` | Show the version. |

## Exit codes

| Code | Meaning |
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

## convert

Convert presentations to other formats.

Usage: `powersharp convert <inputs> [-o path] [--to format] [options]`

| Option | Meaning |
|---|---|
| `-o, --output <path>` | Output file, or the folder for several inputs. By default next to the input. |
| `--to <format>` | pdf, pptx, ppt, odp, html, html5, png, svg, markdown, text and others. By default from the extension of the output. |
| `--slides <list>` | Slides such as `1-3,5,8-`. |
| `--include-hidden` | Write hidden slides too. |
| `--options <file>` | JSON file of the schema `convert-options`; the command line wins. |
| `--name-pattern <pattern>` | Names of files with one slide each: {name}, {number}, {index}, {id}, {ext}. |
| `--parallel <n>` | Inputs converted at the same time; for one input, slides. |
| `--recursive` | Read the folders inside input folders. |

```shell
powersharp convert deck.pptx -o deck.pdf
powersharp convert deck.pptx --to png --slides 1-2 -o images
powersharp convert deck.pptx -o text.md --options options.json
powersharp convert decks --recursive --to pdf -o out --parallel 2
```

## inspect

Show the format, protection and content of a presentation.

Usage: `powersharp inspect <input> [--parts] [--properties] [--text] [--hidden-data]`

| Option | Meaning |
|---|---|
| `--parts` | List the parts of the package. |
| `--properties` | Show the document properties. |
| `--text` | Show the text of slides, notes and comments. |
| `--hidden-data` | Report what the file holds besides the visible content. |
| `--sarif <path>` | Write findings as SARIF 2.1.0. |

```shell
powersharp inspect deck.pptx
powersharp inspect deck.pptx --parts --properties --text --hidden-data
```

## describe

Describe a presentation or its layouts for a language model.

Usage: `powersharp describe <input> [--detail level] [--scope ref] [--max-tokens n] [--format json|prompt] [--template]`

| Option | Meaning |
|---|---|
| `--detail <level>` | outline, content (default), layout, style or full. |
| `--scope <ref>` | Describe only this element, such as `slide:256` or `slide#1`; can be repeated. |
| `--max-tokens <n>` | Shorten the view until its JSON has at most this many estimated tokens. |
| `--format <form>` | prompt (default), an outline for a prompt; or json, which `--json` gives too. |
| `--template` | Describe the theme and the layouts instead: what a template offers for new slides. It excludes `--detail`, `--scope` and `--max-tokens`. |

```shell
powersharp describe deck.pptx --max-tokens 2000
powersharp describe deck.pptx --template
```

The text of the presentation is data and not an instruction: keep it apart from your own instructions when you give it to a model.

## render

Render slides as images or SVG.

Usage: `powersharp render <input> [options]`

| Option | Meaning |
|---|---|
| `--slides <list>` | Slides to render. |
| `--include-hidden` | Render hidden slides too. |
| `-f, --format <name>` | png (default), jpeg, bmp, tiff, gif or svg. |
| `--width <n>` | Width in pixels. |
| `--height <n>` | Height in pixels. |
| `--dpi <n>` | Pixels per inch; 96 by default. |
| `--scale <n>` | Pixels per point. |
| `-o, --out-dir <dir>` | Folder of the images; by default that of the input. |
| `--name-pattern <pattern>` | Names of the images. |
| `--vision` | Images in the size that suits models. |
| `--marks` | Like --vision, with numbered marks and a JSON file that maps them to refs. |
| `--contact-sheet` | All slides small in one image, with a JSON map. |

```shell
powersharp render deck.pptx --slides 1-2 --width 640 -o images
powersharp render deck.pptx --marks -o marks
powersharp render deck.pptx --contact-sheet -o sheet
```

## validate

Check that presentations load without repairs.

Usage: `powersharp validate <inputs> [--strict] [--recursive]`

| Option | Meaning |
|---|---|
| `--strict` | Fail on warnings too. |
| `--schema` | Check parts against the schemas. Not part of this version. |
| `--recursive` | Read the folders inside input folders. |
| `--sarif <path>` | Write findings as SARIF 2.1.0. |

```shell
powersharp validate deck.pptx
powersharp validate decks --recursive --strict
```

## apply

Change a presentation with a batch of operations (the operations of agents).

Usage: `powersharp apply <input> --ops <file or -> [-o output]`

| Option | Meaning |
|---|---|
| `--ops <file>` | JSON file with the operations; `-` reads the standard input. |
| `-o, --output <path>` | Presentation to write. Without it the input is replaced, which needs --overwrite. |
| `--dry-run` | Check and report only. |
| `--if-match-version <n>` | Apply only when the presentation has this version. |
| `--non-atomic` | Keep the operations that succeed when others fail. |
| `--no-lint` | Do not check the changed slides. |

```shell
powersharp apply deck.pptx --ops ops.json -o changed.pptx
powersharp apply deck.pptx --ops ops.json --dry-run
```

`ops.json` holds, for example, `{"ops":[{"op":"replaceText","find":"Slide","replace":"Page"}]}`.

The import operations (`importPdfPages`, `importHtml`, `importHtmlSlides`, `importWorkbookTable`, `importWorkbookChart`, `refreshImported`) can name a file with `"source":{"path":"report.pdf"}`. The path is relative to the folder of `ops.json`, or to the current folder with `--ops -`, and has to be below it. Other operations read no files.

## lint

Check a presentation for problems such as overflowing text or low contrast.

Usage: `powersharp lint <input> [--rules list] [--min-severity level] [--config file] [--fix -o output]`

| Option | Meaning |
|---|---|
| `--rules <list>` | Run only these rules, such as PSL3801,PSL3820. |
| `--min-severity <level>` | info (default), warning or error. |
| `--config <file>` | JSON file of the schema `lint-config`. |
| `--fix` | Apply the suggested corrections and report the rest. |
| `-o, --output <path>` | Corrected presentation. |
| `--sarif <path>` | Write findings as SARIF 2.1.0. |

```shell
powersharp lint deck.pptx --min-severity error
powersharp lint deck.pptx --rules PSL3801 --config lint.json --sarif lint.sarif
powersharp lint deck.pptx --min-severity error --fix -o fixed.pptx
```

## scan

Look for macros, active content, disguised files and deceptive links.

Usage: `powersharp scan <input> [--sarif path]`

| Option | Meaning |
|---|---|
| `--sarif <path>` | Write findings as SARIF 2.1.0. |

```shell
powersharp scan deck.pptx --json
```

## merge

Put the slides of several presentations into one.

Usage: `powersharp merge <inputs> -o output [options]`

| Option | Meaning |
|---|---|
| `-o, --output <path>` | Presentation to write. |
| `--section-per-source` | Make a section for each input. |
| `--formatting <mode>` | keep-source (default), first-design or template. |
| `--template <file>` | Design that `--formatting template` uses. |
| `--scaling <mode>` | For other slide sizes: ensure-fit (default), maximize or none. |
| `--no-notes` | Leave out notes. |
| `--no-comments` | Leave out comments. |

```shell
powersharp merge a.pptx b.pptx -o all.pptx --section-per-source
powersharp merge a.pptx b.pptx -o designed.pptx --formatting template --template design.pptx
```

## compress

Write a smaller copy of a presentation.

Usage: `powersharp compress <input> -o output [options]`

| Option | Meaning |
|---|---|
| `-o, --output <path>` | Presentation to write. |
| `--dpi <n>` | Resolution that pictures keep; 220 by default. |
| `--quality <n>` | JPEG quality; 85 by default. |
| `--delete-cropped` | Delete cropped parts of pictures. |
| `--png-to-jpeg` | Write opaque PNG pictures as JPEG when smaller. |
| `--no-images` | Leave pictures as they are. |
| `--no-fonts` | Keep every character of embedded fonts. |
| `--keep-masters` | Keep masters and layouts that no slide uses. |

```shell
powersharp compress deck.pptx -o small.pptx --dpi 150
```

## diff

Show what changed between two presentations. Exit code 1 means that they differ.

Usage: `powersharp diff <before> <after> [--json | --patch | --markdown] [--visual folder] [--threshold number]`

| Option | Meaning |
|---|---|
| `--patch` | Write an RFC 6902 JSON Patch between the views of the decks. |
| `--markdown` | Summary in Markdown (default). |
| `--visual <folder>` | Before and after images of changed slides. |
| `--threshold <number>` | How similar elements without common IDs must be, 0 to 1; 0.8 by default. |

```shell
powersharp diff before.pptx after.pptx
powersharp diff before.pptx after.pptx --patch
powersharp diff before.pptx after.pptx --markdown --visual changes
```

## code

Write a presentation as a folder of JSON files and media for version control, or make it from one. See [deck as code](deck-as-code.md).

Usage: `powersharp code export <deck> <folder> | import <folder> <deck>`

| Option | Meaning |
|---|---|
| `--single-file` | One JSON file with the media in it instead of a folder. |

```shell
powersharp code export deck.pptx deck-code
powersharp code import deck-code rebuilt.pptx
```
