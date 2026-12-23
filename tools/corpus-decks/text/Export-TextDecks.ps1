# Export-TextDecks.ps1: the PowerPoint side of GenerateTextDecks.cs (T12.17.06, T12.11.04).
#
#   Export-TextDecks.ps1 -Folder <dir> -Step PowerPoint -Application $app   # opens embed-*.pptx, control-none.pptx and warps-embedded.pptx without a window,
#                                                                          # writes a PDF of each and copies of the embed*.pptx decks saved by PowerPoint
#   powershell.exe -File Export-TextDecks.ps1 -Folder <dir> -Step Pictures  # Windows PowerShell 5.1: draws the pages of warps-embedded.pdf as warps-1.png and warps-2.png
#
# Slide.Export draws a fallback font for embedded fonts when the deck has no window; the PDF export uses them.
param([Parameter(Mandatory)] [string] $Folder, [ValidateSet('PowerPoint', 'Pictures')] [string] $Step = 'PowerPoint', $Application)
$ErrorActionPreference = 'Stop'
if ($Step -eq 'PowerPoint') {
    foreach ($name in 'embedded-font-full', 'embedded-font-subset', 'embed-full', 'embed-subset', 'embed-cff', 'control-none', 'warps-embedded') {
        if (-not (Test-Path "$Folder\$name.pptx")) { continue }
        $deck = $Application.Presentations.Open("$Folder\$name.pptx", 0, -1, 0)
        $deck.RemovePersonalInformation = -1
        $deck.SaveAs("$Folder\$name.pdf", 32)
        if ($name -like 'embed*') { $deck.SaveCopyAs("$Folder\$name-powerpoint.pptx", 24, -1) }
        $deck.Saved = -1
        $deck.Close()
        $name
    }
    return
}

Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Data.Pdf.PdfDocument, Windows.Data.Pdf, ContentType = WindowsRuntime]
$null = [Windows.Storage.StorageFile, Windows.Storage, ContentType = WindowsRuntime]
$null = [Windows.Storage.Streams.InMemoryRandomAccessStream, Windows.Storage.Streams, ContentType = WindowsRuntime]
Add-Type -AssemblyName System.Drawing
$tasks = [WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 }
$operation = ($tasks | Where-Object { $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
$action = ($tasks | Where-Object { $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction' })[0]
function Wait-Result($Value, $Type) { $task = $operation.MakeGenericMethod($Type).Invoke($null, @($Value)); $task.Wait(); $task.Result }
$file = Wait-Result ([Windows.Storage.StorageFile]::GetFileFromPathAsync("$Folder\warps-embedded.pdf")) ([Windows.Storage.StorageFile])
$document = Wait-Result ([Windows.Data.Pdf.PdfDocument]::LoadFromFileAsync($file)) ([Windows.Data.Pdf.PdfDocument])
for ($i = 0; $i -lt $document.PageCount; $i++) {
    $memory = New-Object Windows.Storage.Streams.InMemoryRandomAccessStream
    $options = New-Object Windows.Data.Pdf.PdfPageRenderOptions
    $options.DestinationWidth = 1920
    $options.DestinationHeight = 1080
    $action.Invoke($null, @($document.GetPage($i).RenderToStreamAsync($memory, $options))).Wait()
    $stream = [IO.WindowsRuntimeStreamExtensions]::AsStream($memory)
    $drawn = [Drawing.Bitmap]::new($stream)

    # The renderer multiplies the size by the scale of the display.
    $picture = [Drawing.Bitmap]::new(1920, 1080, [Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $graphics = [Drawing.Graphics]::FromImage($picture)
    $graphics.InterpolationMode = 'HighQualityBilinear'
    $graphics.PixelOffsetMode = 'Half'
    $graphics.DrawImage($drawn, [Drawing.Rectangle]::new(0, 0, 1920, 1080), 0, 0, $drawn.Width, $drawn.Height, 'Pixel')
    $graphics.Dispose()
    $picture.Save("$Folder\warps-$($i + 1).png", [Drawing.Imaging.ImageFormat]::Png)
    $picture.Dispose()
    $drawn.Dispose()
}
