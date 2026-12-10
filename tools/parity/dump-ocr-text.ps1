# PowerShell 판(sxs-macro)이 수락 화면의 이름 줄을 Windows 글자 읽기로 읽은 것을 적는다 — 새 판(sxs-cli ocr-names)과 견줄 정답지.
#   먼저: sxs-cli ocr-names --shots <저장 화면 폴더> --data <data> --out <새 판.txt>     (수락 화면만 골라 읽는다)
#   그다음: powershell -File dump-ocr-text.ps1 -Root <sxs-macro 폴더> -Like <새 판.txt> -Out <정답지.txt> [-Shots <저장 화면 폴더>]
#   새 판.txt 의 「A 화면」 줄에 있는 화면만 읽는다. 두 파일을 줄 단위로 견준다 (줄마다 화면 이름이 있어서 순서는 상관없다).
#   sxs-macro 폴더는 읽기만 한다. **읽은 글자(다른 사람의 닉네임)는 적지 않는다** — 글자 수와 지문(SHA-256 앞 16자리)만 적는다.
#   그래도 저장 화면에서 나온 것이라 정답지는 저장소에 올리지 않는다.
#     T <화면> k=<칸> try=<몇 번째 방식> len=<글자 수> <지문 또는 ->     한 번 읽은 것 (lib\names.ps1 의 OcrImage + Read-OcrText)
#     P <화면> k=<칸> len=<글자 수> <지문 또는 -> texts=<가짓수>          Read-NameTexts 가 대표로 고른 글자
param([Parameter(Mandatory)][string]$Root, [Parameter(Mandatory)][string]$Like, [Parameter(Mandatory)][string]$Out, [string]$Shots = '')
$ErrorActionPreference = 'Stop'
$Here = $Root
if (-not $Shots) { $Shots = Join-Path $Here 'tests\shots' }
$Shots = (Resolve-Path -LiteralPath $Shots).Path.TrimEnd('\')
Add-Type -AssemblyName System.Drawing
. (Join-Path $Here 'lib\blacklist.ps1')
. (Join-Path $Here 'lib\names.ps1')
if (-not (Initialize-Ocr)) { throw ('글자 읽기를 켤 수 없어서 정답지를 못 만들어요: ' + $script:OcrErr) }
$sha = [Security.Cryptography.SHA256]::Create()
function Get-Mark([string]$s) {
    if (-not $s) { return '-' }
    return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($s))) -replace '-', '').Substring(0, 16).ToLower()
}
$L = New-Object System.Collections.Generic.List[string]
$L.Add('# sxs ocr-names v1')
$frames = @(Get-Content -LiteralPath $Like -Encoding UTF8 | Where-Object { $_ -like 'A *' } | ForEach-Object { $_.Substring(2) })
$people = 0
foreach ($rel in $frames) {
    $L.Add('A ' + $rel)
    $b0 = [Drawing.Image]::FromFile((Join-Path $Shots $rel.Replace('/', '\'))); $bmp = New-Object Drawing.Bitmap $b0; $b0.Dispose()
    try {
        # Get-MatchPeople 과 같은 차례 (노란 칸 = 나 → 건너뜀 · 이름 줄이 없는 칸 → 건너뜀)
        for ($k = 0; $k -lt 4; $k++) {
            $slot = $NameSlots[$k]
            if ([SxsNames]::CountYellow($bmp, $slot) -gt 500) { continue }
            $band = [SxsNames]::FindBand($bmp, $slot)
            if ($band.IsEmpty) { continue }
            $people++
            for ($i = 0; $i -lt $OcrTries.Count; $i++) {
                $im = [SxsNames]::OcrImage($bmp, $band, $OcrTries[$i][0], $OcrTries[$i][1])
                try { $s = (Read-OcrText $im).Trim() } finally { $im.Dispose() }
                $L.Add(('T {0} k={1} try={2} len={3} {4}' -f $rel, $k, $i, $s.Length, (Get-Mark $s)))
            }
            $r = Read-NameTexts $bmp $band
            $L.Add(('P {0} k={1} len={2} {3} texts={4}' -f $rel, $k, ([string]$r.Text).Length, (Get-Mark ([string]$r.Text)), @($r.Texts).Count))
        }
    } finally { $bmp.Dispose() }
}
[IO.File]::WriteAllLines($Out, $L, (New-Object Text.UTF8Encoding $false))
Write-Host ('accept {0} frames, {1} names -> {2}' -f $frames.Count, $people, $Out)
