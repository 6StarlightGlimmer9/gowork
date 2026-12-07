$ErrorActionPreference = 'Stop'
$dir = 'd:\glimhan\gowork\UrlGlass\src'
$ico = Join-Path $dir 'app.ico'
$sizes = @(16, 32, 48, 256)
$images = New-Object System.Collections.ArrayList
$preview = $null

foreach ($s in $sizes) {
    $pixels = New-Object 'byte[]' ($s * $s * 4)
    $maskRow = [int]([math]::Ceiling($s / 32.0) * 4)
    $mask = New-Object 'byte[]' ($maskRow * $s)
    $x0 = 0.06; $x1 = 0.94; $y0 = 0.06; $y1 = 0.94; $rad = 0.22

    for ($y = 0; $y -lt $s; $y++) {
        $v = $y / ($s - 1)
        for ($x = 0; $x -lt $s; $x++) {
            $u = $x / ($s - 1)
            $bb = 0.0; $gg = 0.0; $rv = 0.0; $av = 0

            if ($u -ge $x0 -and $u -le $x1 -and $v -ge $y0 -and $v -le $y1) {
                $dx = 0.0; $dy = 0.0
                if ($u -lt $x0 + $rad) { $dx = $x0 + $rad - $u }
                elseif ($u -gt $x1 - $rad) { $dx = $u - ($x1 - $rad) }
                if ($v -lt $y0 + $rad) { $dy = $y0 + $rad - $v }
                elseif ($v -gt $y1 - $rad) { $dy = $v - ($y1 - $rad) }

                if ($dx * $dx + $dy * $dy -le $rad * $rad) {
                    $t = $u * 0.6 + $v * 0.4
                    $rv = 36 + (10 - 36) * $t
                    $gg = 74 + (18 - 74) * $t
                    $bb = 140 + (38 - 140) * $t

                    $gd = ($u - 0.18) * ($u - 0.18) + ($v - 0.18) * ($v - 0.18)
                    $glow = 0.0
                    if ($gd -lt 0.16) { $glow = (1 - $gd / 0.16) * 0.45 }
                    $rv += $glow * 45; $gg += $glow * 90; $bb += $glow * 70

                    $arrow = $false
                    if ($v -ge 0.455 -and $v -le 0.545 -and $u -ge 0.25 -and $u -le 0.62) { $arrow = $true }
                    if (-not $arrow) {
                        $ax = 0.55; $ay = 0.27; $bx = 0.82; $by = 0.50; $cx = 0.55; $cy = 0.73
                        $d1 = ($u - $bx) * ($ay - $by) - ($ax - $bx) * ($v - $by)
                        $d2 = ($u - $cx) * ($by - $cy) - ($bx - $cx) * ($v - $cy)
                        $d3 = ($u - $ax) * ($cy - $ay) - ($cx - $ax) * ($v - $ay)
                        $neg = ($d1 -lt 0) -or ($d2 -lt 0) -or ($d3 -lt 0)
                        $pos = ($d1 -gt 0) -or ($d2 -gt 0) -or ($d3 -gt 0)
                        if (-not ($neg -and $pos)) { $arrow = $true }
                    }
                    if ($arrow) {
                        $k = ($u - 0.25) / 0.57
                        if ($k -lt 0) { $k = 0 }
                        if ($k -gt 1) { $k = 1 }
                        $rv = 124 + (235 - 124) * $k
                        $gg = 216 + (247 - 216) * $k
                        $bb = 255
                    }

                    $edge = [math]::Min([math]::Min($u - $x0, $x1 - $u), [math]::Min($v - $y0, $y1 - $v))
                    if ($edge -lt 0.028) {
                        $rv = $rv * 0.45 + 159 * 0.55
                        $gg = $gg * 0.45 + 228 * 0.55
                        $bb = $bb * 0.45 + 255 * 0.55
                    }
                    if ($rv -gt 255) { $rv = 255 }
                    if ($gg -gt 255) { $gg = 255 }
                    if ($bb -gt 255) { $bb = 255 }
                    $av = 255
                }
            }

            $dst = (($s - 1 - $y) * $s + $x) * 4
            $pixels[$dst] = [byte]$bb
            $pixels[$dst + 1] = [byte]$gg
            $pixels[$dst + 2] = [byte]$rv
            $pixels[$dst + 3] = [byte]$av
            if ($av -eq 0) {
                $mrow = $s - 1 - $y
                $midx = $mrow * $maskRow + [int][math]::Floor($x / 8)
                $mask[$midx] = [byte]([int]$mask[$midx] -bor (0x80 -shr ($x % 8)))
            }
        }
    }

    $hdr = New-Object 'byte[]' 40
    [BitConverter]::GetBytes([int]40).CopyTo($hdr, 0)
    [BitConverter]::GetBytes([int]$s).CopyTo($hdr, 4)
    [BitConverter]::GetBytes([int]($s * 2)).CopyTo($hdr, 8)
    [BitConverter]::GetBytes([System.Int16]1).CopyTo($hdr, 12)
    [BitConverter]::GetBytes([System.Int16]32).CopyTo($hdr, 14)
    $data = New-Object 'byte[]' (40 + $pixels.Length + $mask.Length)
    $hdr.CopyTo($data, 0)
    $pixels.CopyTo($data, 40)
    $mask.CopyTo($data, 40 + $pixels.Length)
    [void]$images.Add(@{ Size = $s; Data = $data })
    if ($s -eq 256) { $preview = $pixels }
}

$ms = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($ms)
$bw.Write([System.UInt16]0)
$bw.Write([System.UInt16]1)
$bw.Write([System.UInt16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($im in $images) {
    $dim = if ($im.Size -ge 256) { 0 } else { $im.Size }
    $bw.Write([byte]$dim)
    $bw.Write([byte]$dim)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([System.UInt16]1)
    $bw.Write([System.UInt16]32)
    $bw.Write([System.UInt32]$im.Data.Length)
    $bw.Write([System.UInt32]$offset)
    $offset += $im.Data.Length
}
foreach ($im in $images) { $bw.Write($im.Data) }
$bw.Flush()
[IO.File]::WriteAllBytes($ico, $ms.ToArray())

$ps = 256
$stride = 768
$bm = New-Object 'byte[]' (54 + $stride * $ps)
$bm[0] = 66; $bm[1] = 77
[BitConverter]::GetBytes([int]$bm.Length).CopyTo($bm, 2)
[BitConverter]::GetBytes([int]54).CopyTo($bm, 10)
[BitConverter]::GetBytes([int]40).CopyTo($bm, 14)
[BitConverter]::GetBytes([int]$ps).CopyTo($bm, 18)
[BitConverter]::GetBytes([int]$ps).CopyTo($bm, 22)
[BitConverter]::GetBytes([System.Int16]1).CopyTo($bm, 26)
[BitConverter]::GetBytes([System.Int16]24).CopyTo($bm, 28)
[BitConverter]::GetBytes([int]($stride * $ps)).CopyTo($bm, 34)
for ($y = 0; $y -lt $ps; $y++) {
    for ($x = 0; $x -lt $ps; $x++) {
        $src = (($ps - 1 - $y) * $ps + $x) * 4
        $dst = 54 + $y * $stride + $x * 3
        $bm[$dst] = $preview[$src]
        $bm[$dst + 1] = $preview[$src + 1]
        $bm[$dst + 2] = $preview[$src + 2]
    }
}
[IO.File]::WriteAllBytes((Join-Path $dir '_icon_preview.bmp'), $bm)
$bw.Dispose()
$ms.Dispose()
"ICO bytes = $((Get-Item $ico).Length)"
"Preview bytes = $((Get-Item (Join-Path $dir '_icon_preview.bmp')).Length)"
