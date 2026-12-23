# Export-ChartCorpus.ps1: the PowerPoint side of GenerateChartCorpus.cs (T17.27.01, T17.27.03).
#
#   Export-ChartCorpus.ps1 -Application $app -Folder <dir> -Name charts-default
#
# Opens <dir>\<name>.pptx without a window and writes <name>-powerpoint.pptx (saved by PowerPoint), <name>\slide<n>.png (1280 x 720) and <name>-boxes.json: the boxes in points
# that the object model reports for the plot area, the title and the legend, relative to the frame of the chart, and the scales of the axes.
# Slides with a region map are left out: PowerPoint would ask a map service for them.
param([Parameter(Mandatory)] $Application, [Parameter(Mandatory)] [string] $Folder, [Parameter(Mandatory)] [string] $Name, [int[]] $Skip = @())
$ErrorActionPreference = 'Stop'

function Read-Box($Item, $Prefix = '') {
    $box = [ordered]@{}
    foreach ($side in 'Left', 'Top', 'Width', 'Height') { $box[$side.ToLowerInvariant()] = [Math]::Round([double]$Item."$Prefix$side", 2) }
    $box
}

$null = New-Item -ItemType Directory -Force "$Folder\$Name"
$deck = $Application.Presentations.Open("$Folder\$Name.pptx", 0, -1, 0)
$boxes = @()
try {
    $deck.RemovePersonalInformation = -1
    for ($number = 1; $number -le $deck.Slides.Count; $number++) {
        if ($Skip -contains $number) { continue }
        $slide = $deck.Slides.Item($number)
        $slide.Export("$Folder\$Name\slide$number.png", 'PNG', 1280, 720)
        $chart = $slide.Shapes.Item($slide.Shapes.Count).Chart
        $entry = [ordered]@{ slide = $number }

        # The extended types refuse most of these; what is refused is left out.
        try { $entry.plotInner = Read-Box $chart.PlotArea 'Inside' } catch { }
        try { $entry.plotOuter = Read-Box $chart.PlotArea } catch { }
        try { if ($chart.HasTitle) { $entry.title = Read-Box $chart.ChartTitle } } catch { }
        try { if ($chart.HasLegend) { $entry.legend = Read-Box $chart.Legend } } catch { }
        $axes = @()
        foreach ($group in 1, 2) {
            try {
                if ($chart.HasAxis(2, $group)) {
                    $axis = $chart.Axes(2, $group)
                    $axes += [ordered]@{ group = $group; minimum = $axis.MinimumScale; maximum = $axis.MaximumScale; majorUnit = $axis.MajorUnit }
                }
            } catch { }
        }
        if ($axes) { $entry.valueAxes = $axes }
        $boxes += $entry
    }

    $deck.SaveCopyAs("$Folder\$Name-powerpoint.pptx", 24, 0)
}
finally {
    $deck.Saved = -1
    $deck.Close()
}

[IO.File]::WriteAllText("$Folder\$Name-boxes.json", (ConvertTo-Json $boxes -Depth 5).Replace("`r`n", "`n") + "`n")
"$Name $($boxes.Count) slides"
