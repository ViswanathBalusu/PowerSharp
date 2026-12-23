# Opens the decks of GenerateCheckDecks in PowerPoint and lists what its animation pane and its transition settings hold
# (T20.27.04, docs/testing/animation-powerpoint-check.md).
#
#   $app = New-Object -ComObject PowerPoint.Application
#   ./tools/PowerPointCheck/Check-Animations.ps1 $app <folder> <report.tsv>
#
# A deck that would have to be repaired is refused, because OpenAndRepair is off. One line of the report is one difference; a deck without
# differences has the line "ok".
param([Parameter(Mandatory)] $app, [Parameter(Mandatory)] [string] $Folder, [Parameter(Mandatory)] [string] $Report)

$triggers = @{ 1 = 'OnClick'; 2 = 'WithPrevious'; 3 = 'AfterPrevious'; 4 = 'OnClick'; 5 = 'OnClick' }
$lines = [Collections.Generic.List[string]]::new()
foreach ($list in Get-ChildItem $Folder -Filter 'check-*.tsv' | Sort-Object Name) {
    $path = [IO.Path]::ChangeExtension($list.FullName, '.pptx')
    try { $deck = $app.Presentations.Open2007($path, -1, 0, 0, 0) } catch { $lines.Add("$($list.BaseName)`trefused`t$($_.Exception.Message)"); continue }
    $before = $lines.Count
    try {
        $rows = Get-Content $list.FullName | ForEach-Object { , ($_ -split "`t") }
        $slides = @($rows | Where-Object { $_[0] -eq 'slide' })
        if ($deck.Slides.Count -ne $slides.Count) { $lines.Add("$($list.BaseName)`tslides`t$($slides.Count)`t$($deck.Slides.Count)") }
        $effects = @{}
        foreach ($row in $rows) { if ($row[0] -eq 'effect') { if (!$effects[$row[1]]) { $effects[$row[1]] = [Collections.Generic.List[string]]::new() }; $effects[$row[1]].Add($row[3] + '|' + $row[4] + '|' + $row[6]) } }
        $entries = 0
        foreach ($row in $slides) {
            $slide = $deck.Slides.Item([int]$row[1])
            $found = [Collections.Generic.List[string]]::new()
            $sequences = [Collections.Generic.List[object]]::new()
            $sequences.Add($slide.TimeLine.MainSequence)
            for ($i = 1; $i -le $slide.TimeLine.InteractiveSequences.Count; $i++) { $sequences.Add($slide.TimeLine.InteractiveSequences.Item($i)) }
            foreach ($sequence in $sequences) {
                for ($i = 1; $i -le $sequence.Count; $i++) {
                    $effect = $sequence.Item($i)
                    $class = if ($effect.EffectType -in 83, 84, 85) { 'MediaCall' } elseif ($effect.Exit) { 'Exit' } elseif ($effect.EffectType -eq 0 -or $effect.EffectType -ge 86 -and $effect.EffectType -le 149) { 'MotionPath' } elseif ($effect.EffectType -ge 54 -and $effect.EffectType -le 82) { 'Emphasis' } else { 'Entrance' }
                    $found.Add($effect.Shape.Name + '|' + $class + '|' + $triggers[[int]$effect.Timing.TriggerType] + '|' + [int]$effect.EffectType)
                }
            }
            $entries += $found.Count
            $want = @($effects[$row[1]] | Where-Object { $_ })
            $have = @($found | ForEach-Object { $_.Substring(0, $_.LastIndexOf('|')) })
            if (($want -join ';') -ne ($have -join ';')) { $lines.Add("$($list.BaseName)`tslide $($row[1]) $($row[2])`t$($want -join ';')`t$($found -join ';')") }
            $transition = [int]$slide.SlideShowTransition.EntryEffect
            if (($row[3] -ne '') -ne ($transition -ne 0)) { $lines.Add("$($list.BaseName)`tslide $($row[1]) $($row[2])`ttransition $($row[3])`t$transition") }
        }
        if ($lines.Count -eq $before) { $lines.Add("$($list.BaseName)`tok") }
        $lines.Add("$($list.BaseName)`tcounted`t$($slides.Count) slides`t$entries entries")
    }
    finally { $deck.Close() }
}
[IO.File]::WriteAllLines($Report, $lines)