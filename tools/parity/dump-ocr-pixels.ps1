# PowerShell 판(sxs-macro)이 글자 읽기에 넣는 그림의 지문을 적는다 — 새 판(sxs-cli ocr-pixels)과 견줄 정답지.
#   powershell -File dump-ocr-pixels.ps1 -Root <sxs-macro 폴더> -Out <정답지.txt> [-Shots <저장 화면 폴더>] [-Only <폴더 이름>]
#   그다음: sxs-cli ocr-pixels --shots <저장 화면 폴더> --out <새 판.txt>  → 두 파일을 줄 단위로 견준다 (줄마다 파일 이름이 있어서 순서는 상관없다)
#   sxs-macro 폴더는 읽기만 한다. **글자는 읽지 않는다** — 그림만 만들어 크기와 지문(모든 점의 FNV-1a 64)을 적는다.
#     N <화면> k=<칸> try=<몇 번째 방식> <지문>   수락 화면의 이름 줄 (lib\names.ps1 의 OcrImage · 방식 다섯 가지)
#     K <화면> scale=<배율> <지문>               확인 창을 찾는 범위 (lib\claim.ps1 의 Find-ClaimConfirm 이 그리는 그림 · 1배 · 2배)
param([Parameter(Mandatory)][string]$Root, [Parameter(Mandatory)][string]$Out, [string]$Shots = '', [string]$Only = '')
$ErrorActionPreference = 'Stop'
$Here = $Root
if (-not $Shots) { $Shots = Join-Path $Here 'tests\shots' }
$Shots = (Resolve-Path -LiteralPath $Shots).Path.TrimEnd('\')
Add-Type -AssemblyName System.Drawing
. (Join-Path $Here 'lib\blacklist.ps1')
. (Join-Path $Here 'lib\names.ps1')
. (Join-Path $Here 'lib\claim.ps1')
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public static class SxsPixelDump {
    // 24비트 그림은 색 세 칸, 그 밖은 투명도까지 네 칸
    public static string Fingerprint(Bitmap b) {
        bool rgb = b.PixelFormat == PixelFormat.Format24bppRgb;
        int bpp = rgb ? 3 : 4;
        BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, rgb ? PixelFormat.Format24bppRgb : PixelFormat.Format32bppArgb);
        try {
            byte[] row = new byte[b.Width * bpp];
            ulong h = 14695981039346656037UL;
            for (int y = 0; y < b.Height; y++) {
                Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), row, 0, row.Length);
                for (int i = 0; i < row.Length; i++) h = unchecked((h ^ row[i]) * 1099511628211UL);
            }
            return b.Width + "x" + b.Height + "x" + bpp + ":" + h.ToString("x16");
        } finally { b.UnlockBits(d); }
    }
}
'@
$L = New-Object System.Collections.Generic.List[string]
$L.Add('# sxs ocr-pixels v1')
$files = @(Get-ChildItem $Shots -Recurse -Filter *.png | Sort-Object FullName)
$n = 0
foreach ($f in $files) {
    $rel = $f.FullName.Substring($Shots.Length + 1).Replace('\', '/')
    if ($Only -and (Split-Path -Leaf $f.DirectoryName) -ne $Only) { continue }
    $b0 = [Drawing.Image]::FromFile($f.FullName); $bmp = New-Object Drawing.Bitmap $b0; $b0.Dispose()
    try {
        $n++
        if ($bmp.Width -ne 900 -or $bmp.Height -ne 1600) { $L.Add('X ' + $rel); continue }
        # 이름 줄: Get-MatchPeople 과 같은 차례 (노란 칸 = 나 → 건너뜀 · 이름 줄이 없는 칸 → 건너뜀)
        for ($k = 0; $k -lt 4; $k++) {
            $slot = $NameSlots[$k]
            if ([SxsNames]::CountYellow($bmp, $slot) -gt 500) { continue }
            $band = [SxsNames]::FindBand($bmp, $slot)
            if ($band.IsEmpty) { continue }
            for ($i = 0; $i -lt $OcrTries.Count; $i++) {
                $im = [SxsNames]::OcrImage($bmp, $band, $OcrTries[$i][0], $OcrTries[$i][1])
                try { $L.Add(('N {0} k={1} try={2} {3}' -f $rel, $k, $i, [SxsPixelDump]::Fingerprint($im))) } finally { $im.Dispose() }
            }
        }
        # 확인 창 범위: Find-ClaimConfirm 이 그리는 그대로
        $a = $ClaimArea
        $w = $a[2] - $a[0]; $h = $a[3] - $a[1]
        $src = New-Object Drawing.Rectangle $a[0], $a[1], $w, $h
        foreach ($scale in 1, 2) {
            $im = New-Object Drawing.Bitmap ($w * $scale), ($h * $scale)
            try {
                $g = [Drawing.Graphics]::FromImage($im)
                try {
                    $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                    $g.DrawImage($bmp, (New-Object Drawing.Rectangle 0, 0, $im.Width, $im.Height), $src, [Drawing.GraphicsUnit]::Pixel)
                } finally { $g.Dispose() }
                $L.Add(('K {0} scale={1} {2}' -f $rel, $scale, [SxsPixelDump]::Fingerprint($im)))
            } finally { $im.Dispose() }
        }
    } finally { $bmp.Dispose() }
}
[IO.File]::WriteAllLines($Out, $L, (New-Object Text.UTF8Encoding $false))
Write-Host ('{0} frames, {1} lines -> {2}' -f $n, $L.Count, $Out)
