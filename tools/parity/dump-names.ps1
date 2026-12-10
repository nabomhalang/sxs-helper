# PowerShell 판(sxs-macro)이 저장 화면에서 찾는 「내 칸 · 이름 줄 · 이름 그림」 을 그대로 적는다 — 새 판(C#)의 정답지.
#   powershell -File dump-names.ps1 -Root <sxs-macro 폴더> -Out <정답지.txt> [-Shots <저장 화면 폴더>]
#   그다음: sxs-cli names --golden <정답지.txt> --shots <저장 화면 폴더>
#   sxs-macro 폴더는 읽기만 한다. 글자는 읽지 않는다 (닉네임이 정답지에 안 들어감) — 자리 · 크기 · 점 모양의 지문만.
#   그래도 저장 화면에서 나온 것이라 정답지는 저장소에 올리지 않는다.
param([Parameter(Mandatory)][string]$Root, [Parameter(Mandatory)][string]$Out, [string]$Shots = '')
$ErrorActionPreference = 'Stop'
$Here = $Root
if (-not $Shots) { $Shots = Join-Path $Here 'tests\shots' }
Add-Type -AssemblyName System.Drawing
. (Join-Path $Here 'lib\blacklist.ps1')
. (Join-Path $Here 'lib\names.ps1')
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public static class SxsNamesDump {
    // 이름 그림의 지문: 어두운 점(초록 < 128)을 1 로 본 FNV-1a
    public static string Fingerprint(Bitmap b) {
        BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        byte[] f;
        int st;
        try { st = d.Stride; f = new byte[st * b.Height]; Marshal.Copy(d.Scan0, f, 0, f.Length); } finally { b.UnlockBits(d); }
        uint h = 2166136261;
        for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) { h = unchecked((h ^ (f[y * st + x * 3 + 1] < 128 ? 1u : 0u)) * 16777619); }
        return b.Width + "x" + b.Height + ":" + h.ToString("x8");
    }
}
'@
$inv = [Globalization.CultureInfo]::InvariantCulture
$L = New-Object System.Collections.Generic.List[string]
$L.Add('# sxs names v1')
$files = @(Get-ChildItem $Shots -Recurse -Filter *.png | Sort-Object FullName)
$prev = @($null, $null, $null, $null)
foreach ($f in $files) {
    $rel = $f.FullName.Substring($Shots.Length + 1).Replace('\', '/')
    $b0 = [Drawing.Image]::FromFile($f.FullName); $bmp = New-Object Drawing.Bitmap $b0; $b0.Dispose()
    $L.Add(('F {0} {1}x{2}' -f $rel, $bmp.Width, $bmp.Height))
    if ($bmp.Width -ne 900 -or $bmp.Height -ne 1600) { $bmp.Dispose(); continue }
    $sigs = @($null, $null, $null, $null)
    for ($k = 0; $k -lt 4; $k++) {
        $slot = $NameSlots[$k]
        $yl = [SxsNames]::CountYellow($bmp, $slot)
        $band = [SxsNames]::FindBand($bmp, $slot)
        $bt = '-'; $gt = '-'
        if (-not $band.IsEmpty) {
            $bt = '{0},{1},{2},{3}' -f $band.X, $band.Y, $band.Width, $band.Height
            $sg = [SxsNames]::Sig($bmp, $band)
            if ($sg) { $gt = [SxsNamesDump]::Fingerprint($sg); $sigs[$k] = $sg }
        }
        $L.Add(('N {0} yellow={1} band={2} sig={3}' -f $k, $yl, $bt, $gt))
    }
    $rd = Get-MatchPeople $bmp
    $L.Add(('M me={0} others={1}' -f $rd.Me, ((@($rd.People) | ForEach-Object { '{0}:{1}' -f $_.Slot, $(if ($_.Sig) { [SxsNamesDump]::Fingerprint($_.Sig) } else { '-' }) }) -join ';')))
    foreach ($p in $rd.People) { if ($p.Sig) { $p.Sig.Dispose() } }
    # 같은 사람인가: 같은 칸의 앞 화면 · 옆 칸
    for ($k = 0; $k -lt 4; $k++) {
        if ($sigs[$k] -and $prev[$k]) { $L.Add(('SAME {0} prev {1}' -f $k, ([SxsNames]::Same($sigs[$k], $prev[$k])).ToString('R', $inv))) }
        if ($k -lt 3 -and $sigs[$k] -and $sigs[$k + 1]) { $L.Add(('SAME {0} next {1}' -f $k, ([SxsNames]::Same($sigs[$k], $sigs[$k + 1])).ToString('R', $inv))) }
    }
    for ($k = 0; $k -lt 4; $k++) { if ($prev[$k]) { $prev[$k].Dispose() }; $prev[$k] = $sigs[$k] }
    $bmp.Dispose()
}
[IO.File]::WriteAllLines($Out, $L, (New-Object Text.UTF8Encoding $false))
Write-Host ('{0} frames, {1} lines -> {2}' -f $files.Count, $L.Count, $Out)
