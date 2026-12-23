# Makes the PowerPoint reference pictures of the document model and theme visual tests (T07.25.01 to 03, T08.12.01).
# The decks are the ones the tests build: run them once with POWERSHARP_VISUAL_OUT set to $Decks, then run this script through
# Invoke-PowerPoint.ps1 with the decks folder and an empty folder for the pictures.
param($app, [string]$Decks, [string]$Out)

function Export-Slides($presentation, $name) {
    $width = 960
    $height = [int][Math]::Round($width * $presentation.PageSetup.SlideHeight / $presentation.PageSetup.SlideWidth)
    for ($i = 1; $i -le $presentation.Slides.Count; $i++) {
        $presentation.Slides.Item($i).Export("$Out\$name-$i.png", 'PNG', $width, $height)
    }
}

foreach ($name in 'docmodel-layering', 'docmodel-headerfooter', 'docmodel-swatches') {
    $p = $app.Presentations.Open("$Decks\$name.pptx", -1, 0, 0)
    Export-Slides $p $name
    $p.Close()
}

# Slide size: PowerPoint changes the size of the source deck itself.
foreach ($case in @(@{ Name = 'docmodel-4x3-to-16x9'; Width = 960; Height = 540 }, @{ Name = 'docmodel-16x9-to-4x3'; Width = 720; Height = 540 })) {
    $p = $app.Presentations.Open("$Decks\$($case.Name)-source.pptx", 0, -1, 0)
    $p.PageSetup.SlideWidth = $case.Width
    $p.PageSetup.SlideHeight = $case.Height
    Export-Slides $p $case.Name
    "$($case.Name):"
    foreach ($shape in $p.Slides.Item(1).Shapes) {
        "  {0:0.##} {1:0.##} {2:0.##} {3:0.##}" -f $shape.Left, $shape.Top, $shape.Width, $shape.Height
    }
    $p.Saved = -1
    $p.Close()
}
