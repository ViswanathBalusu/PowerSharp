# Theme fonts against PowerPoint (TR-THM-005)

`ThemeFontFixtureTests` (tests/PowerSharp.Conformance/Themes) builds one deck per script and font collection: the East Asian and
complex-script slots of the theme are empty and the script list names a typeface. It compares the typeface that PowerSharp asks the fonts
for with what PowerPoint put into its PDF export of the same deck (corpus/fixtures/themes/fonts/expected.json).

Record again after a change of the fixtures, on Windows with PowerPoint:

1. Run the test with `POWERSHARP_FIXTURES_OUT` set to an empty folder outside the repository. It saves the decks there.
2. Run corpus/fixtures/themes/fonts/Get-ThemeFontReferences.ps1 with that folder and a second empty folder. It exports each deck to PDF and
   prints the fonts of every file.
3. Write the family name of each printed font into expected.json (PostScript names such as `TimesNewRomanPSMT` are the family
   "Times New Roman") and note the PowerPoint version in `recordedWith`.

The script fonts of the fixtures must be installed on the machine that records them; a missing one makes PowerPoint substitute another, and
the recording then says nothing about the theme.

Recorded with PowerPoint 16.0 build 20625: every script, Vietnamese (the `Viet` entry) included, takes the script font of the collection.
