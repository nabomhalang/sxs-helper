# PowerShell 판(sxs-macro)이 저장 화면마다 「보상 수령 확인 창」 을 어떻게 봤는지 적는다 (lib\claim.ps1 의 Find-ClaimConfirm) — 새 판의 정답지.
#   powershell -File dump-claim.ps1 -Root <sxs-macro 폴더> -Out <정답지.txt> [-Shots <저장 화면 폴더>] [-Only <폴더 이름 꼴>]
#   그다음: sxs-cli run --replay <폴더> --opt claim --confirm <정답지.txt>  (replay-parity.ps1 -Confirm <정답지.txt>)
#   sxs-macro 폴더는 읽기만 한다. 확인 창인지는 Windows 글자 읽기로 가리지만, **읽은 글자는 적지 않는다** —
#   화면마다 「확인」 단추의 자리(ok) · 누를 칸(tap) 또는 「-」(확인 창이 아님) 만 적는다.
#   그래도 저장 화면에서 나온 것이라 정답지는 저장소에 올리지 않는다.
#   화면 한 장에 글자 읽기를 한두 번 한다 → 장수가 많으면 -Only 로 필요한 폴더만.
param([Parameter(Mandatory)][string]$Root, [Parameter(Mandatory)][string]$Out, [string]$Shots = '', [string]$Only = '')
$ErrorActionPreference = 'Stop'
$Here = $Root
if (-not $Shots) { $Shots = Join-Path $Here 'tests\shots' }
Add-Type -AssemblyName System.Drawing
. (Join-Path $Here 'lib\blacklist.ps1')
. (Join-Path $Here 'lib\names.ps1')
. (Join-Path $Here 'lib\claim.ps1')
if (-not (Initialize-Ocr)) { throw ('글자 읽기를 켤 수 없어서 정답지를 못 만들어요: ' + $script:OcrErr) }
$L = New-Object System.Collections.Generic.List[string]
$L.Add('# sxs claim v1')
$files = @(Get-ChildItem $Shots -Recurse -Filter *.png | Sort-Object FullName)
$n = 0; $found = 0
foreach ($f in $files) {
    $rel = $f.FullName.Substring($Shots.TrimEnd('\').Length + 1).Replace('\', '/')
    if ($Only -and (Split-Path -Leaf $f.DirectoryName) -notlike $Only) { continue }
    $b0 = [Drawing.Image]::FromFile($f.FullName); $bmp = New-Object Drawing.Bitmap $b0; $b0.Dispose()
    try {
        $L.Add(('F {0} {1}x{2}' -f $rel, $bmp.Width, $bmp.Height))
        $n++
        $c = $null
        if ($bmp.Width -eq 900 -and $bmp.Height -eq 1600) { $c = Find-ClaimConfirm $bmp }
        if ($c) { $found++; $L.Add(('C ok={0} tap={1}' -f ($c.Ok -join ','), ($c.Tap -join ','))) } else { $L.Add('C -') }
    } finally { $bmp.Dispose() }
}
[IO.File]::WriteAllLines($Out, $L, (New-Object Text.UTF8Encoding $false))
Write-Host ('{0} frames, confirm {1} -> {2}' -f $n, $found, $Out)
