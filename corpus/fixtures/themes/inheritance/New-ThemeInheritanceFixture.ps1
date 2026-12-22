# Records which colors PowerPoint shows on slides whose layout has a theme override or a color-map override (T08.02.06, TR-THM-006, spec 08 open question 1).
# Builds the deck in -WorkFolder (decks are not committed) with PowerPoint and hand-made override parts, opens it in PowerPoint and writes the colors it shows
# to expected.json next to this script. Run it with PowerPoint installed; it uses no third-party file.
#
# Slide 1: the layout has a theme override only. Slide 2: the layout has a color-map override only and the slide has a:masterClrMapping.
# Slide 3: the layout has both, and the slide has its own theme override and its own color map.
param([string]$WorkFolder = (Join-Path ([IO.Path]::GetTempPath()) 'PowerSharp.ThemeInheritance'))
$ErrorActionPreference = 'Stop'
$dir = [IO.Path]::GetFullPath($WorkFolder)
New-Item -ItemType Directory -Force $dir | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem, System.Drawing
$base = "$dir\base.pptx"
$deck = "$dir\layout-overrides.pptx"
Remove-Item $base, $deck -ErrorAction SilentlyContinue

$app = New-Object -ComObject PowerPoint.Application
$pres = $app.Presentations.Add(0)
for ($s = 1; $s -le 3; $s++) {
    $slide = $pres.Slides.AddSlide($s, $pres.SlideMaster.CustomLayouts.Item($s))
    while ($slide.Shapes.Count -gt 0) { $slide.Shapes.Item(1).Delete() }
    $x = 40
    foreach ($theme in 5, 14, 13) {
        $shape = $slide.Shapes.AddShape(1, $x, 100, 200, 200)
        $shape.Line.Visible = 0
        $shape.Fill.Solid()
        $shape.Fill.ForeColor.ObjectThemeColor = $theme
        $x += 240
    }
}
$pres.SaveAs($base, 24)
$pres.Close()

function Read-Part($zip, $name) { $r = [IO.StreamReader]::new($zip.GetEntry($name).Open()); try { $r.ReadToEnd() } finally { $r.Dispose() } }
function Write-Part($zip, $name, $text) {
    $old = $zip.GetEntry($name); if ($old) { $old.Delete() }
    $w = [IO.StreamWriter]::new($zip.CreateEntry($name).Open()); try { $w.Write($text) } finally { $w.Dispose() }
}
Copy-Item $base $deck
$zip = [IO.Compression.ZipFile]::Open($deck, 'Update')
$a = 'http://schemas.openxmlformats.org/drawingml/2006/main'
function New-Override($accent, $dk, $lt) {
    $slots = [ordered]@{ dk1 = $dk; lt1 = $lt; dk2 = '222222'; lt2 = 'DDDDDD'; accent1 = $accent; accent2 = '200000'; accent3 = '300000'; accent4 = '400000'; accent5 = '500000'; accent6 = '600000'; hlink = '700000'; folHlink = '800000' }
    $body = ($slots.GetEnumerator() | ForEach-Object { "<a:$($_.Key)><a:srgbClr val=`"$($_.Value)`"/></a:$($_.Key)>" }) -join ''
    "<?xml version=`"1.0`" encoding=`"UTF-8`" standalone=`"yes`"?><a:themeOverride xmlns:a=`"$a`"><a:clrScheme name=`"Override`">$body</a:clrScheme></a:themeOverride>"
}
$map = 'accent1="accent1" accent2="accent2" accent3="accent3" accent4="accent4" accent5="accent5" accent6="accent6" hlink="hlink" folHlink="folHlink"'
$inverted = "<p:clrMapOvr><a:overrideClrMapping bg1=`"dk1`" tx1=`"lt1`" bg2=`"dk2`" tx2=`"lt2`" $map/></p:clrMapOvr>"
$plain = "<p:clrMapOvr><a:overrideClrMapping bg1=`"lt1`" tx1=`"dk1`" bg2=`"lt2`" tx2=`"dk2`" $map/></p:clrMapOvr>"
$types = Read-Part $zip '[Content_Types].xml'
function Add-Override($partDir, $part, $n, $xml) {
    Write-Part $zip "ppt/theme/themeOverride$n.xml" $xml
    $rels = "ppt/$partDir/_rels/$part.xml.rels"
    $text = (Read-Part $zip $rels).Replace('</Relationships>', "<Relationship Id=`"rId90`" Type=`"http://schemas.openxmlformats.org/officeDocument/2006/relationships/themeOverride`" Target=`"../theme/themeOverride$n.xml`"/></Relationships>")
    Write-Part $zip $rels $text
    $script:types = $script:types.Replace('</Types>', "<Override PartName=`"/ppt/theme/themeOverride$n.xml`" ContentType=`"application/vnd.openxmlformats-officedocument.themeOverride+xml`"/></Types>")
}
function Set-Map($name, $value) {
    $text = Read-Part $zip $name
    $new = [regex]::Replace($text, '<p:clrMapOvr>.*?</p:clrMapOvr>', $value)
    if ($new -eq $text -and -not $text.Contains($value)) { throw "no clrMapOvr in $name" }
    Write-Part $zip $name $new
}
# Slide 1: the layout has a theme override only. Slide 2: the layout has a color-map override only.
# Slide 3: the layout has both and the slide has its own theme override and color map.
Add-Override 'slideLayouts' 'slideLayout1' 1 (New-Override '00FF00' '111111' 'EEEEEE')
Set-Map 'ppt/slideLayouts/slideLayout2.xml' $inverted
Add-Override 'slideLayouts' 'slideLayout3' 2 (New-Override '00FF00' '111111' 'EEEEEE')
Set-Map 'ppt/slideLayouts/slideLayout3.xml' $inverted
Add-Override 'slides' 'slide3' 3 (New-Override 'FF00FF' '333333' 'CCCCCC')
Set-Map 'ppt/slides/slide3.xml' $plain
Write-Part $zip '[Content_Types].xml' $types
# No personal data in the fixture.
$core = Read-Part $zip 'docProps/core.xml'
$core = [regex]::Replace($core, '<(dc:creator|cp:lastModifiedBy)>[^<]*</\1>', '<$1>PowerSharp</$1>')
Write-Part $zip 'docProps/core.xml' $core
$thumb = $zip.GetEntry('docProps/thumbnail.jpeg')
if ($thumb) { $thumb.Delete(); Write-Part $zip '_rels/.rels' ([regex]::Replace((Read-Part $zip '_rels/.rels'), '<Relationship [^>]*thumbnail[^>]*/>', '')) }
$zip.Dispose()

$pres = $app.Presentations.Open($deck, -1, 0, 0)
$slides = @()
for ($s = 1; $s -le 3; $s++) {
    $slide = $pres.Slides.Item($s)
    $png = "$dir\slide$s.png"
    $slide.Export($png, 'PNG', 960, 540)
    $bmp = [Drawing.Bitmap]::new($png)
    $scale = 960 / $pres.PageSetup.SlideWidth
    $out = foreach ($i in 1..3) {
        $shape = $slide.Shapes.Item($i)
        $bgr = $shape.Fill.ForeColor.RGB
        $om = '{0:X2}{1:X2}{2:X2}' -f ($bgr -band 255), (($bgr -shr 8) -band 255), (($bgr -shr 16) -band 255)
        $px = $bmp.GetPixel([int](($shape.Left + 100) * $scale), [int](($shape.Top + 100) * $scale))
        "{0}(om {1})" -f ('{0:X2}{1:X2}{2:X2}' -f $px.R, $px.G, $px.B), $om
    }
    $bmp.Dispose()
    $slides += [ordered]@{ slide = $s; accent1 = $out[0].Substring(0, 6); bg1 = $out[1].Substring(0, 6); tx1 = $out[2].Substring(0, 6) }
}
$m = $pres.SlideMaster.Theme.ThemeColorScheme
function Get-Hex($index) { $bgr = $m.Colors($index).RGB; '{0:X2}{1:X2}{2:X2}' -f ($bgr -band 255), (($bgr -shr 8) -band 255), (($bgr -shr 16) -band 255) }
$record = [ordered]@{
    application = "Microsoft PowerPoint $($app.Version)"
    master = [ordered]@{ dk1 = (Get-Hex 1); lt1 = (Get-Hex 2); accent1 = (Get-Hex 5) }
    slides = $slides
}
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'expected.json'), ($record | ConvertTo-Json -Depth 4).Replace("`r`n", "`n") + "`n")
$pres.Close()
if ($app.Presentations.Count -eq 0) { $app.Quit() }
