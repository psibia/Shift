# Run with Windows PowerShell -STA. Render each frame from the vector paths.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
function New-IconFrame([int]$size, [bool]$paused) {
    $visual = New-Object System.Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $dc.PushTransform([System.Windows.Media.ScaleTransform]::new($size/64.0,$size/64.0))
    $ice = [System.Windows.Media.LinearGradientBrush]::new([System.Windows.Media.Color]'#DBFFF5',[System.Windows.Media.Color]'#26CDAE',65.0)
    $ice.GradientStops.Add([System.Windows.Media.GradientStop]::new([System.Windows.Media.Color]'#7DFADD',0.45))
    if ($paused) {
        $ice = [System.Windows.Media.LinearGradientBrush]::new([System.Windows.Media.Color]'#D8E9F4',[System.Windows.Media.Color]'#879FB2',65.0)
    }
    $outline = [System.Windows.Media.Pen]::new([System.Windows.Media.Brush]'#8EEDFFFF',1.2)
    $dc.DrawRoundedRectangle($ice,$outline,[System.Windows.Rect]::new(1,1,62,62),18,18)
    $ink = [System.Windows.Media.Brush]'#062936'
    if ($paused) {
        $dc.DrawRoundedRectangle($ink,$null,[System.Windows.Rect]::new(17,15,11,34),3,3)
        $dc.DrawRoundedRectangle($ink,$null,[System.Windows.Rect]::new(36,15,11,34),3,3)
    } else {
        $arrow = 'M 30 11 Q 32 9 34 11 L 54 31 Q 57 35 52 35 L 43 35 L 43 42 Q 43 45 40 45 H 24 Q 21 45 21 42 V 35 L 12 35 Q 7 35 10 31 Z'
        $dc.DrawGeometry($ink,$null,[System.Windows.Media.Geometry]::Parse($arrow))
        $dc.DrawRoundedRectangle($ink,$null,[System.Windows.Rect]::new(21,49,22,5),2.5,2.5)
    }
    $dc.Pop()
    $dc.Close()
    $bitmap = [System.Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[System.Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $buffer = New-Object System.IO.MemoryStream
    $encoder.Save($buffer)
    return ,$buffer.ToArray()
}
$sizes = 16,20,24,32,40,48,64,128,256
foreach ($name in 'Shift','Paused') {
    $frames = @{}
    foreach ($size in $sizes) { $frames[$size] = New-IconFrame $size ($name -eq 'Paused') }
    $file = [System.IO.BinaryWriter]::new([System.IO.File]::Create((Join-Path $PSScriptRoot "..\Assets\$name.ico")))
    try {
        $file.Write([uint16]0)
        $file.Write([uint16]1)
        $file.Write([uint16]$sizes.Count)
        $offset = 6 + 16 * $sizes.Count
        foreach ($size in $sizes) {
            $file.Write([byte]($size % 256))
            $file.Write([byte]($size % 256))
            $file.Write([uint16]0)
            $file.Write([uint16]1)
            $file.Write([uint16]32)
            $file.Write([uint32]$frames[$size].Length)
            $file.Write([uint32]$offset)
            $offset += $frames[$size].Length
        }
        foreach ($size in $sizes) { $file.Write([byte[]]$frames[$size]) }
    } finally { $file.Dispose() }
}
