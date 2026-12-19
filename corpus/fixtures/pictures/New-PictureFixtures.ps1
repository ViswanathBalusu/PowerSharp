# Makes the PowerPoint-saved decks of the picture fixture set (T14.01.06, SR-IMG-014 to SR-IMG-019) with the object model of PowerPoint.
#
# It is written for the wrapper that runs one script against a hidden PowerPoint of its own:
#   & Invoke-PowerPoint.ps1 -ScriptPath New-PictureFixtures.ps1 -ArgumentList <output folder>
# $app is the PowerPoint Application object and $out the folder that receives the decks. The two images are made here.
# Every deck has Presentation.RemovePersonalInformation set before it is saved, so that the files carry no name.
#
#   svg-picture.pptx              an inserted SVG picture
#   svg-picture-link.pptx         the same picture with a link to the source of the SVG (asvg:svgBlip@r:link) and a14:useLocalDpi
#   artistic-effect-picture.pptx  a picture with the artistic effect "Glow edges" and its HD Photo original
#
# The output of PowerPoint is not byte for byte reproducible (it writes the time of the save), so the files of the
# corpus store are the record; this script records how they were made.
param($app, $out)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$work = Join-Path $out 'inputs'
[void](New-Item -ItemType Directory -Force $work)
$utf8 = New-Object System.Text.UTF8Encoding $false

function Save-Deck($pres, [string]$name) {
    $pres.RemovePersonalInformation = -1
    $pres.SaveAs((Join-Path $out $name), 24)   # ppSaveAsOpenXMLPresentation
    $pres.Close()
}

function Edit-Entry($zip, [string]$name, [scriptblock]$edit) {
    $entry = $zip.GetEntry($name)
    $reader = New-Object System.IO.StreamReader $entry.Open()
    $text = $reader.ReadToEnd()
    $reader.Dispose()
    $entry.Delete()
    $writer = New-Object System.IO.StreamWriter ($zip.CreateEntry($name).Open()), $utf8
    $writer.Write((& $edit $text))
    $writer.Dispose()
}

# ---- the images --------------------------------------------------------------------------------------------------
$svg = Join-Path $work 'mark.svg'
[System.IO.File]::WriteAllText($svg, '<svg xmlns="http://www.w3.org/2000/svg" width="96" height="48" viewBox="0 0 96 48"><rect width="96" height="48" fill="#2f6fab"/><circle cx="24" cy="24" r="16" fill="#f0c040"/><path d="M48 12h40v8H48zM48 28h28v8H48z" fill="#ffffff"/></svg>', $utf8)

$photo = Join-Path $work 'photo.png'
$bitmap = New-Object System.Drawing.Bitmap 160, 120, ([System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
for ($y = 0; $y -lt 120; $y++) {
    for ($x = 0; $x -lt 160; $x++) {
        $distance = [Math]::Sqrt(($x - 80) * ($x - 80) + ($y - 60) * ($y - 60))
        $color = if ($distance -lt 36) { [System.Drawing.Color]::FromArgb(230, 120 + $x % 80, 60) } else { [System.Drawing.Color]::FromArgb([int]($x * 1.5), [int]($y * 2), 160) }
        $bitmap.SetPixel($x, $y, $color)
    }
}
$bitmap.Save($photo, [System.Drawing.Imaging.ImageFormat]::Png)
$bitmap.Dispose()

# ---- svg-picture ---------------------------------------------------------------------------------------------------
$p = $app.Presentations.Add(0)
$a = $p.Slides.Add(1, 12).Shapes.AddPicture($svg, 0, -1, 100, 100)   # ppLayoutBlank
$a.Name = 'Svg picture'
$a.AlternativeText = 'A yellow disc and two white bars'
Save-Deck $p 'svg-picture.pptx'

# ---- svg-picture-link ----------------------------------------------------------------------------------------------
# The object model cannot set the link, so the markup of the first deck is patched; PowerPoint then opens and saves the patched file.
$base = Join-Path $work 'base-svg-picture-link.pptx'
Copy-Item (Join-Path $out 'svg-picture.pptx') $base -Force
$zip = [System.IO.Compression.ZipFile]::Open($base, 'Update')
Edit-Entry $zip 'ppt/slides/slide1.xml' {
    param($t)
    $t = $t.Replace('<a:extLst><a:ext uri="{96DAC541-7B7A-43D3-8B79-37D633B846F1}">', '<a:extLst><a:ext uri="{28A0092B-C50C-407E-A947-70E740481C1C}"><a14:useLocalDpi xmlns:a14="http://schemas.microsoft.com/office/drawing/2010/main" val="0"/></a:ext><a:ext uri="{96DAC541-7B7A-43D3-8B79-37D633B846F1}">')
    [regex]::Replace($t, '(<asvg:svgBlip [^>]*r:embed="rId\d+")', '$1 r:link="rId8"')
}
Edit-Entry $zip 'ppt/slides/_rels/slide1.xml.rels' {
    param($t)
    $t.Replace('</Relationships>', '<Relationship Id="rId8" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="https://example.com/mark.svg" TargetMode="External"/></Relationships>')
}
$zip.Dispose()
$p = $app.Presentations.Open($base, 0, 0, 0)
$p.Slides.Item(1).Shapes.Item(1).Left = 120
Save-Deck $p 'svg-picture-link.pptx'

# ---- artistic-effect-picture ----------------------------------------------------------------------------------------
$p = $app.Presentations.Add(0)
$a = $p.Slides.Add(1, 12).Shapes.AddPicture($photo, 0, -1, 100, 100)
$a.Name = 'Edited picture'
$a.AlternativeText = 'An orange disc on a blue gradient'
[void]$a.Fill.PictureEffects.Insert(12)   # msoEffectGlowEdges
Save-Deck $p 'artistic-effect-picture.pptx'
