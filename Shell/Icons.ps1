Add-Type -AssemblyName System.Drawing
$source=[Drawing.Bitmap]::new("$PSScriptRoot\..\OkkTools\Cat.png")
$sizes=16,20,24,32,40,48,64,96,128,256
$writer=[IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\..\OkkTools\OkkTools.ico"))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset=6+16*$sizes.Count
    $frames=@()
    foreach($n in ($sizes + @(150,44,84))){
        $bmp=[Drawing.Bitmap]::new($n,$n)
        $g=[Drawing.Graphics]::FromImage($bmp)
        $g.InterpolationMode='HighQualityBicubic'
        $g.PixelOffsetMode='Half'
        $g.DrawImage($source,0,0,$n,$n)
        $g.Dispose()
        $stream=[IO.MemoryStream]::new()
        $bmp.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        $bytes=$stream.ToArray()
        $stream.Dispose()
        if($n -eq 84){[IO.File]::WriteAllBytes("$PSScriptRoot\..\OkkTools\Header.png",$bytes);continue}
        if($n -in 150,44){
            $name=if($n -eq 150){'Logo.png'}else{'Small.png'}
            [IO.File]::WriteAllBytes((Join-Path $out $name),$bytes)
            continue
        }
        $dim=$n%256
        $writer.Write([byte[]]@($dim,$dim,0,0,1,0,32,0))
        $writer.Write([int]$bytes.Length)
        $writer.Write([int]$offset)
        $offset+=$bytes.Length
        $frames+=,$bytes
    }
    foreach($frame in $frames){$writer.Write([byte[]]$frame)}
} finally {$writer.Dispose();$source.Dispose()}
