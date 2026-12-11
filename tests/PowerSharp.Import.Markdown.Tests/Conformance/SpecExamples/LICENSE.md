# License of the specification examples

`commonmark-0.31.2.json` holds the 652 examples (Markdown input and expected HTML, with the section each belongs to) of the CommonMark Spec, version 0.31.2, extracted unchanged by `tools/SpecExamplesGen` from the published specification (https://spec.commonmark.org/0.31.2/), cached at `docs/standards/cache/commonmark-spec-0-31-2.html` (not committed).

CommonMark Spec by John MacFarlane (https://spec.commonmark.org) is licensed under a Creative Commons Attribution-ShareAlike 4.0 International License (CC BY-SA 4.0, https://creativecommons.org/licenses/by-sa/4.0/). The extracted examples remain under that license; the only change is the format (JSON instead of HTML). They are test data: they are embedded in the test assembly only and are not part of any PowerSharp package, and the MIT license of PowerSharp does not apply to them.

The GitHub Flavored Markdown examples quoted in `Parsing/InlineParserTests.cs` (strikethrough, examples 491 to 493; extended autolinks, examples 622 to 635) come from the GitHub Flavored Markdown Spec (https://github.github.com/gfm/), also licensed under CC BY-SA 4.0.
