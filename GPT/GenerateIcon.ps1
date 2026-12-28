$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assetDir = Join-Path $PSScriptRoot 'Assets'
New-Item -ItemType Directory -Force -Path $assetDir | Out-Null
function New-GptBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size,$size,[System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.SmoothingMode='AntiAlias'; $g.PixelOffsetMode='HighQuality'; $g.Clear([System.Drawing.Color]::Transparent)
    $scale=$size/512.0; $rect=New-Object System.Drawing.RectangleF([single](42*$scale),[single](42*$scale),[single](428*$scale),[single](428*$scale)); $path=New-Object System.Drawing.Drawing2D.GraphicsPath; $r=108*$scale
    $path.AddArc($rect.X,$rect.Y,$r*2,$r*2,180,90); $path.AddArc($rect.Right-$r*2,$rect.Y,$r*2,$r*2,270,90); $path.AddArc($rect.Right-$r*2,$rect.Bottom-$r*2,$r*2,$r*2,0,90); $path.AddArc($rect.X,$rect.Bottom-$r*2,$r*2,$r*2,90,90); $path.CloseFigure()
    $bg=New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect,[System.Drawing.Color]::FromArgb(255,12,25,48),[System.Drawing.Color]::FromArgb(255,24,55,90),45); $g.FillPath($bg,$path)
    $border=New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(130,100,190,255),[single](5*$scale)); $g.DrawPath($border,$path)
    $coords=@(@(256,130),@(282,230),@(382,256),@(282,282),@(256,382),@(230,282),@(130,256),@(230,230),@(256,130)); $points=New-Object 'System.Drawing.PointF[]' $coords.Count
    for($i=0;$i -lt $coords.Count;$i++){ $points[$i]=New-Object System.Drawing.PointF([single](256+($coords[$i][0]-256)*1.25)*$scale,[single](256+($coords[$i][1]-256)*1.25)*$scale) }
    $pen=New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255,107,225,255),[single](31*$scale)); $pen.LineJoin='Round'; $pen.StartCap='Round'; $pen.EndCap='Round'; $g.DrawLines($pen,$points)
    $center=New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255,225,250,255)); $d=62*$scale; $g.FillEllipse($center,[single](256*$scale-$d/2),[single](256*$scale-$d/2),$d,$d)
    $node=New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255,92,190,255)); $d=34*$scale; $g.FillEllipse($node,[single]((256+(356-256)*1.25)*$scale-$d/2),[single]((256+(168-256)*1.25)*$scale-$d/2),$d,$d); $g.FillEllipse($node,[single]((256+(156-256)*1.25)*$scale-$d/2),[single]((256+(344-256)*1.25)*$scale-$d/2),$d,$d)
    $g.Dispose(); $bg.Dispose(); $border.Dispose(); $pen.Dispose(); $center.Dispose(); $node.Dispose(); $path.Dispose(); return $bmp
}
$large=New-GptBitmap 512; $large.Save((Join-Path $assetDir 'GPT.png'),[System.Drawing.Imaging.ImageFormat]::Png); $large.Dispose()
$sizes=@(16,24,32,40,48,64,128,256); $images=@()
foreach($s in $sizes){ $b=New-GptBitmap $s; $ms=New-Object System.IO.MemoryStream; $b.Save($ms,[System.Drawing.Imaging.ImageFormat]::Png); $images+=,$ms.ToArray(); $ms.Dispose(); $b.Dispose() }
$fs=[System.IO.File]::Create((Join-Path $assetDir 'GPT.ico')); $w=New-Object System.IO.BinaryWriter($fs); $w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count); $offset=6+16*$sizes.Count
for($i=0;$i -lt $sizes.Count;$i++){ $s=$sizes[$i]; $dim=if($s -eq 256){[byte]0}else{[byte]$s}; $w.Write($dim); $w.Write($dim); $w.Write([byte]0); $w.Write([byte]0); $w.Write([UInt16]1); $w.Write([UInt16]32); $w.Write([UInt32]$images[$i].Length); $w.Write([UInt32]$offset); $offset+=$images[$i].Length }
foreach($bytes in $images){$w.Write($bytes)}; $w.Flush(); $w.Dispose(); $fs.Dispose(); Write-Host 'Generated GPT.png and multi-resolution GPT.ico'
