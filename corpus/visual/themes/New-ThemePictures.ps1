# Makes the PowerPoint reference pictures of the theme visual tests (T08.12.02 and T08.12.04).
# The decks, the theme and the template are the ones the tests build: run the tests of PowerSharp.Rendering.Tests.ThemeVisuals once with
# POWERSHARP_VISUAL_OUT set to $Decks, then run this script through Invoke-PowerPoint.ps1 with that folder and an empty folder for the
# pictures. The tests read the pictures from the corpus, or from POWERSHARP_VISUAL_REFERENCES.
param($app, [string]$Decks, [string]$Out)

function Export-Slides($presentation, $name) {
    $width = 960
    $height = [int][Math]::Round($width * $presentation.PageSetup.SlideHeight / $presentation.PageSetup.SlideWidth)
    for ($i = 1; $i -le $presentation.Slides.Count; $i++) {
        $presentation.Slides.Item($i).Export("$Out\$name-$i.png", 'PNG', $width, $height)
    }
}

# Nothing is saved, so no file receives the name of the account.
$p = $app.Presentations.Open("$Decks\theme-style-matrix.pptx", -1, 0, 0)
Export-Slides $p 'theme-style-matrix'
$p.Close()

# ApplyTheme keeps the masters and replaces their theme, which is what the Colors, Fonts and Effects commands of the Design tab do. (A theme
# file without masters, applied as a whole, makes PowerPoint replace the master with one of its own.) The colors and typefaces are those of
# ThemeDecks.Applied; the effects command takes the fill, line, effect and background styles from the theme file.
$p = $app.Presentations.Open("$Decks\theme-apply-source.pptx", 0, -1, 0)
$theme = $p.SlideMaster.Theme
$colors = @{ 1 = 0x901070; 3 = 0x204020; 5 = 0x608000; 6 = 0x3030C0 }  # msoThemeColorSchemeIndex, as 0xBBGGRR
foreach ($index in $colors.Keys) { $theme.ThemeColorScheme.Colors($index).RGB = $colors[$index] }
$theme.ThemeFontScheme.MajorFont.Item(1).Name = 'Georgia'
$theme.ThemeFontScheme.MinorFont.Item(1).Name = 'Verdana'
$theme.ThemeEffectScheme.Load("$Decks\theme-apply.thmx")
Export-Slides $p 'theme-apply-theme'
$p.Saved = -1
$p.Close()
$p = $app.Presentations.Open("$Decks\theme-apply-source.pptx", 0, -1, 0)
$p.ApplyTemplate("$Decks\theme-apply-template.pptx")
Export-Slides $p 'theme-apply-design'
$p.Saved = -1
$p.Close()
