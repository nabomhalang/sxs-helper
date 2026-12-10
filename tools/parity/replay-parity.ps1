# 던전 매크로 몸통 맞춰 보기: PowerShell 판(sxs-macro)과 새 판(sxs-cli run --replay)을 같은 저장 화면으로 돌려 기록을 줄 단위로 견준다.
#   powershell -File replay-parity.ps1 -Old <sxs-macro 복사본> -Shots <저장 화면 폴더> -Cli <sxs-cli.exe> -Data <이 저장소의 data> -Out <기록을 둘 폴더>
#
#   두 판이 같은 기록을 내려면 시계와 난수가 같아야 한다. 그래서 PowerShell 판을 그대로 두지 않고,
#   복사본에 macro-parity.ps1 을 만들어 Start-Run 바로 앞에 이것들을 끼운다 (원래 macro.ps1 은 안 고친다):
#     · Start-Sleep · Get-Date 를 가짜 시계로 (기다리면 시각만 간다 — 새 판의 VirtualClock 과 같음)
#     · 난수에 씨앗 (같은 씨앗이면 .NET Framework 와 .NET 10 이 같은 순서로 낸다)
#     · 한 번 찍는 데 드는 것으로 칠 시간 (새 판의 --capture-ms)
#   **꼭 복사본에서** 돌린다: 복사본 폴더에 macro-parity.ps1 · seen.json · seen\ (수락 화면에서 읽은 이름) 이 생긴다. 끝나면 seen 은 지운다.
#   에뮬레이터는 쓰지 않는다. 저장 화면 폴더는 읽기만 한다. 기록에는 파일 이름 · 화면 이름 · 누른 점만 적힌다.
#
#   -Shots 아래 폴더 하나가 재생 하나. 던전은 -Dungeons @{ 폴더이름 = 던전id } 로 (없으면 haesingung).
#   옵션 묶음마다 · 찍는 시간 0 / 900 마다 돌리고, 다르면 처음 달라진 줄 둘레를 보여 준다. 다른 것이 있으면 끝 코드 1.
#   「결과에서 보상 받기」 묶음: 새 판의 재생은 확인 창을 글자로 읽지 않는다. PowerShell 판이 화면마다 낸 답을 dump-claim.ps1 로 적어
#   -Confirm <정답지> 로 주면 그 답대로 본다. 안 주면 늘 「확인 창이 아니다」 라서, 확인 창이 나오는 재생은 그 줄부터 달라진다.
#   -Ocr 을 주면 새 판도 Windows 글자 읽기로 직접 읽는다 (sxs-cli run --ocr windows) — 정답지 없이 두 판이 각자 읽은 결과를 견준다.
param(
    [Parameter(Mandatory)][string]$Old, [Parameter(Mandatory)][string]$Shots, [Parameter(Mandatory)][string]$Cli,
    [Parameter(Mandatory)][string]$Data, [Parameter(Mandatory)][string]$Out,
    [hashtable]$Dungeons = @{}, [int[]]$Seeds = @(12345, 7), [string]$Only = '', [string]$Confirm = '', [switch]$Ocr, [string[]]$Pick = @())
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
# 쓰던 폴더에서는 돌리지 않는다: PowerShell 판이 여기에 「최근 만난 사람」 을 적고, 끝나면 이 도구가 그것들을 지운다.
#   막 복사한 폴더에는 아래 것들이 없다. (도중에 끊겨서 남은 것이라면 복사본인지 확인하고 손으로 지운 뒤 다시.)
foreach ($used in 'blacklist.json', 'seen.json', 'seen', 'status.json', 'macro.log') {
    if (Test-Path -LiteralPath (Join-Path $Old $used)) {
        throw ('-Old 폴더에 {0} 이(가) 있어요. 쓰던 폴더로 보여서 멈춰요 — 새로 복사한 폴더를 주세요.' -f $used)
    }
}
if (-not (Test-Path -LiteralPath $Out)) { $null = New-Item -ItemType Directory -Path $Out }

# 복사본에 macro-parity.ps1 만들기
$src = [IO.File]::ReadAllText((Join-Path $Old 'macro.ps1'), [Text.Encoding]::UTF8)
$shim = @'
# ---- 맞춰 보기용 (복사본에만) ----
$script:VNow = [datetime]::ParseExact('2026-01-01 09:00:00', 'yyyy-MM-dd HH:mm:ss', [Globalization.CultureInfo]::InvariantCulture)
function Start-Sleep { param([int]$Seconds = 0, [int]$Milliseconds = 0) $script:VNow = $script:VNow.AddMilliseconds($Seconds * 1000 + $Milliseconds) }
function Get-Date { param([string]$Format) if ($Format) { return $script:VNow.ToString($Format) }; return $script:VNow }
$Rng = New-Object System.Random ([int]$env:PARITY_SEED)
$script:ParityCaptureMs = [int]$env:PARITY_CAPTURE_MS
$script:ParityGetScreen = ${function:Get-Screen}
function Get-Screen { $script:VNow = $script:VNow.AddMilliseconds($script:ParityCaptureMs); return (& $script:ParityGetScreen) }
$LogFile = $env:PARITY_LOG
if (Test-Path -LiteralPath $LogFile) { Remove-Item -LiteralPath $LogFile }
# ---- 여기까지 ----

'@
$at = $src.LastIndexOf("`nStart-Run")
if ($at -lt 0) { throw 'macro.ps1 에서 Start-Run 줄을 못 찾았어요' }
$parity = Join-Path $Old 'macro-parity.ps1'
[IO.File]::WriteAllText($parity, ($src.Substring(0, $at + 1) + $shim + $src.Substring($at + 1)), (New-Object Text.UTF8Encoding $true))

# 이름 · PowerShell 판 인자 · 새 판 인자
$claimNew = @('--opt', 'claim'); if ($Confirm) { $claimNew += @('--confirm', $Confirm) }
$sets = @(
    @{ Name = 'default'; Old = @(); New = @() },
    @{ Name = 'noblack'; Old = @('-NoBlacklist'); New = @('--opt', 'no-blacklist') },
    @{ Name = 'claim'; Old = @('-ClaimReward'); New = $claimNew },
    @{ Name = 'nothumb-skip'; Old = @('-NoThumbs', '-SkipPartner', '-NoBreaks'); New = @('--opt', 'no-thumbs,skip-partner,no-breaks') },
    @{ Name = 'other'; Old = @(); New = @(); Other = $true },
    @{ Name = 'stopat'; Old = @('-StopAtTarget', '-MaxCycles', '1'); New = @('--opt', 'stop-at-target', '--max-cycles', '1') },
    @{ Name = 'normal'; Old = @('-Difficulty', 'normal'); New = @('--difficulty', 'normal') },
    # 지난 시간으로 멈추는 것: 가짜 시계라 바로 밟힌다 (아는 화면이 1분 안 나옴 · 정한 시간 36초)
    @{ Name = 'idle1'; Old = @('-IdleLimitMin', '1'); New = @('--idle-min', '1') },
    @{ Name = 'hours'; Old = @('-MaxHours', '0.01'); New = @('--max-hours', '0.01') })
if ($Ocr) { foreach ($s in $sets) { $s.New = @($s.New) + @('--ocr', 'windows') } }
if ($Pick.Count -gt 0) { $sets = @($sets | Where-Object { $Pick -contains $_.Name }) }     # -Pick claim,default 처럼 몇 묶음만
$same = 0; $diff = 0
foreach ($dir in Get-ChildItem -LiteralPath $Shots -Directory | Sort-Object Name) {
    if ($Only -and $dir.Name -notlike $Only) { continue }
    $home0 = 'haesingung'; if ($Dungeons.ContainsKey($dir.Name)) { $home0 = [string]$Dungeons[$dir.Name] }
    foreach ($s in $sets) {
        foreach ($cap in 0, 900) {
            foreach ($seed in $Seeds) {
                if ($seed -ne $Seeds[0] -and ($s.Name -ne 'default' -or $cap -ne 900)) { continue }   # 다른 씨앗은 기본 묶음에서만
                $dungeon = $home0
                if ($s.Other) { if ($dungeon -eq 'haesingung') { $dungeon = 'gisinsan' } else { $dungeon = 'haesingung' } }
                $tag = '{0}.{1}.c{2}.s{3}' -f $dir.Name, $s.Name, $cap, $seed
                $oldLog = Join-Path $Out ($tag + '.old.log'); $newLog = Join-Path $Out ($tag + '.new.log')
                $env:PARITY_SEED = [string]$seed; $env:PARITY_CAPTURE_MS = [string]$cap; $env:PARITY_LOG = $oldLog
                $oa = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $parity, '-Replay', $dir.FullName, '-Dungeon', $dungeon) + $s.Old
                & powershell.exe @oa 2>$null | Out-Null
                $na = @('run', '--replay', $dir.FullName, '--data', $Data, '--dungeon', $dungeon, '--seed', [string]$seed, '--capture-ms', [string]$cap, '--log', $newLog) + $s.New
                & $Cli @na 2>$null | Out-Null
                $a = @(); if (Test-Path -LiteralPath $oldLog) { $a = @(Get-Content -LiteralPath $oldLog -Encoding UTF8) }
                $b = @(); if (Test-Path -LiteralPath $newLog) { $b = @(Get-Content -LiteralPath $newLog -Encoding UTF8) }
                $n = [Math]::Max($a.Count, $b.Count); $first = -1
                for ($i = 0; $i -lt $n; $i++) { if ($i -ge $a.Count -or $i -ge $b.Count -or $a[$i] -cne $b[$i]) { $first = $i; break } }
                if ($first -lt 0 -and $a.Count -gt 0) { $same++; Write-Output ('SAME {0} lines={1}' -f $tag, $a.Count); continue }
                $diff++
                Write-Output ('DIFF {0} old={1} new={2} first={3}' -f $tag, $a.Count, $b.Count, $first)
                for ($i = [Math]::Max(0, $first - 2); $i -le $first + 2; $i++) {
                    if ($i -lt $a.Count) { Write-Output ('   [{0}] old: {1}' -f $i, $a[$i]) }
                    if ($i -lt $b.Count) { Write-Output ('   [{0}] new: {1}' -f $i, $b[$i]) }
                }
            }
        }
    }
}
# 수락 화면에서 읽은 이름은 남기지 않는다
foreach ($leftover in 'seen', 'seen.json', 'status.json', 'STOP') {
    $p = Join-Path $Old $leftover
    if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force }
}
Write-Output ('TOTAL same={0} diff={1}' -f $same, $diff)
if ($diff -gt 0) { exit 1 }
# 하나도 안 돌았으면 통과가 아니다 (-Only · -Pick 이 아무것도 못 고른 것)
if ($same -eq 0) { Write-Output '아무것도 돌지 않았어요 (-Only · -Pick 을 확인해 주세요)'; exit 2 }
