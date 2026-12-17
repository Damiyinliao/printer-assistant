Add-Type -AssemblyName System.Drawing
$file = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'scanner.ico')))
$sizes = @(16,24,32,48,64,128,256)
try {
    $file.Write([int16]0); $file.Write([int16]1); $file.Write([int16]$sizes.Count)
    $offset = 6 + 16*$sizes.Count
    $streams = foreach($size in $sizes) {
        $bmp = [Drawing.Bitmap]::new($size,$size)
        $g = [Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = 'AntiAlias'
        $g.ScaleTransform(($size/64.0),($size/64.0))
        $shape = [Drawing.Drawing2D.GraphicsPath]::new()
        $shape.AddArc(2,2,24,24,180,90); $shape.AddArc(38,2,24,24,270,90)
        $shape.AddArc(38,38,24,24,0,90); $shape.AddArc(2,38,24,24,90,90); $shape.CloseFigure()
        $teal = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(0,101,98))
        $mint = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(133,253,209))
        $g.FillPath($teal,$shape)
        $g.FillRectangle([Drawing.Brushes]::White,18,12,28,12)
        $g.FillRectangle($mint,11,27,42,16)
        $g.FillEllipse($teal,44,30,5,5)
        $g.FillRectangle($teal,16,36,32,11)
        $g.FillRectangle([Drawing.Brushes]::White,19,39,26,14)
        $g.FillRectangle($teal,23,43,18,2); $g.FillRectangle($teal,23,47,13,2)
        $stream = [IO.MemoryStream]::new()
        $bmp.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
        $file.Write([byte]($size % 256)); $file.Write([byte]($size % 256))
        $file.Write([int16]0); $file.Write([int16]1); $file.Write([int16]32)
        $file.Write([int32]$stream.Length); $file.Write([int32]$offset); $offset += $stream.Length
        $g.Dispose(); $bmp.Dispose(); $teal.Dispose(); $mint.Dispose(); $shape.Dispose()
        $stream
    }
    foreach ($stream in $streams) { $file.Write($stream.ToArray()); $stream.Dispose() }
} finally { $file.Dispose() }
