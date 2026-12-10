# 블랙리스트 · 최근 만난 사람 장부 맞춰 보기: PowerShell 판(sxs-macro)이 실제로 쓴 파일과 새 판(sxs-cli)을 견준다.
#   powershell -File people-parity.ps1 -Old <sxs-macro 복사본> -Shots <저장 화면 폴더> -Cli <sxs-cli.exe> -Data <이 저장소의 data> -Work <임시 폴더>
#   먼저 replay-parity.ps1 을 한 번 돌려 둔다 (복사본에 macro-parity.ps1 이 있어야 한다). **꼭 복사본에서.**
#
#   -Shots 아래 폴더(재생)마다:
#     1) PowerShell 판을 재생으로 돌려 「최근 만난 사람」(seen.json · 이름 그림)을 만들고, 새 판이 그 파일을 읽는가
#     2) 새 판도 같은 재생을 돌려 (--people · --ocr windows) 기록과 「최근 만난 사람」 이 같은가 — 읽은 글자 · 때 · 이름 그림까지
#     3) PowerShell 판 코드로 그중 한 사람을 블랙리스트에 넣고(이름 그림) 두 판을 돌려 기록이 같은가 (걸려서 거절하는 흐름)
#     4) 읽힌 이름을 블랙리스트에 적어 넣고(글자만) 두 판을 돌려 기록이 같은가
#   -NoOcr: 새 판이 글자를 안 읽는다 (이름 그림으로만) → 2) 의 읽은 글자와 4) 는 건너뛰고, 새 판에만 있는 「글자 읽기 없음」 줄은 빼고 견준다.
#
#   **다른 사람의 닉네임을 다루는 도구다.** 닉네임은 화면에 찍지 않는다 (수 · 같음/다름만 · 다른 줄을 보여 줄 때는 「*」 로 가린다).
#   끝나면 복사본의 seen · blacklist 와 -Work 아래에 만든 것(새 판 장부 · 기록)을 지운다. 저장 화면 폴더는 읽기만 한다.
param(
    [Parameter(Mandatory)][string]$Old, [Parameter(Mandatory)][string]$Shots, [Parameter(Mandatory)][string]$Cli,
    [Parameter(Mandatory)][string]$Data, [Parameter(Mandatory)][string]$Work,
    [hashtable]$Dungeons = @{}, [string[]]$Only = @(), [switch]$NoOcr)
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
foreach ($used in 'blacklist.json', 'blacklist', 'seen.json', 'seen', 'status.json', 'macro.log') {
    if (Test-Path -LiteralPath (Join-Path $Old $used)) {
        throw ('-Old 폴더에 {0} 이(가) 있어요. 쓰던 폴더로 보여서 멈춰요 — 새로 복사한 폴더를 주세요.' -f $used)
    }
}
$parity = Join-Path $Old 'macro-parity.ps1'
if (-not (Test-Path -LiteralPath $parity)) { throw '-Old 폴더에 macro-parity.ps1 이 없어요. replay-parity.ps1 을 먼저 한 번 돌려 주세요.' }
$new = Join-Path $Work 'people-new'; $logs = Join-Path $Work 'people-logs'
foreach ($d in $new, $logs) { if (Test-Path -LiteralPath $d) { throw ('{0} 이(가) 이미 있어요. 지우고 다시 돌려 주세요.' -f $d) } }
$null = New-Item -ItemType Directory -Path $logs -Force
$ocrArgs = @('--ocr', 'windows'); if ($NoOcr) { $ocrArgs = @() }

function Clean-Old([switch]$Black) {
    $names = @('seen', 'seen.json', 'status.json', 'STOP')
    if ($Black) { $names += @('blacklist', 'blacklist.json') }
    foreach ($n in $names) { $p = Join-Path $Old $n; if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force } }
}
function Reset-New([switch]$Black) {
    if ($Black -and (Test-Path -LiteralPath $new)) { Remove-Item -LiteralPath $new -Recurse -Force }
    if (-not (Test-Path -LiteralPath $new)) { $null = New-Item -ItemType Directory -Path $new }
    foreach ($n in 'seen', 'seen.json') { $p = Join-Path $new $n; if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force } }
}
function Copy-Black {
    Reset-New -Black
    Copy-Item -LiteralPath (Join-Path $Old 'blacklist.json') -Destination $new
    if (Test-Path -LiteralPath (Join-Path $Old 'blacklist')) { Copy-Item -LiteralPath (Join-Path $Old 'blacklist') -Destination $new -Recurse }
}
function Run-Old([string]$frames, [string]$dungeon, [int]$cap, [string]$log) {
    $env:PARITY_SEED = '12345'; $env:PARITY_CAPTURE_MS = [string]$cap; $env:PARITY_LOG = $log
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $parity -Replay $frames -Dungeon $dungeon 2>$null | Out-Null
}
function Run-New([string]$frames, [string]$dungeon, [int]$cap, [string]$log) {
    $na = @('run', '--replay', $frames, '--data', $Data, '--dungeon', $dungeon, '--seed', '12345', '--capture-ms', [string]$cap, '--log', $log, '--people', $new) + $ocrArgs
    & $Cli @na 2>$null | Out-Null
}
function Mask([string]$line) { return ($line -replace '「[^」]*」', '「*」') }
$script:Same = 0; $script:Diff = 0
# 두 기록을 줄 단위로 견준다. 돌려주는 것 = 걸려서 거절한 줄들 (PowerShell 판 기록에서)
function Compare-Logs([string]$tag, [string]$ol, [string]$nl) {
    $a = @(); if (Test-Path -LiteralPath $ol) { $a = @(Get-Content -LiteralPath $ol -Encoding UTF8) }
    $b = @(); if (Test-Path -LiteralPath $nl) { $b = @(Get-Content -LiteralPath $nl -Encoding UTF8) }
    $noReader = 0
    if ($NoOcr) {
        $noReader = @($b | Where-Object { $_ -like '*블랙리스트는 이름 그림으로만 맞춰요)' }).Count
        $b = @($b | Where-Object { $_ -notlike '*블랙리스트는 이름 그림으로만 맞춰요)' })
    }
    $first = -1; $m = [Math]::Max($a.Count, $b.Count)
    for ($i = 0; $i -lt $m; $i++) { if ($i -ge $a.Count -or $i -ge $b.Count -or $a[$i] -cne $b[$i]) { $first = $i; break } }
    $declined = @($a | Where-Object { $_ -like '*블랙리스트에 있는*거절했어요*' })
    $how = @($declined | ForEach-Object { if ($_ -match '거절했어요 \(([^·]+) ·') { Mask $Matches[1].Trim() } }) -join ' / '
    if ($first -lt 0 -and $a.Count -gt 0) {
        $script:Same++
        $extra = ''; if ($NoOcr) { $extra = ' (새 판에만 있는 「글자 읽기 없음」 줄 {0})' -f $noReader }
        Write-Output ('  SAME {0} lines={1} 블랙리스트 거절={2} [{3}]{4}' -f $tag, $a.Count, $declined.Count, $how, $extra)
        return
    }
    $script:Diff++
    Write-Output ('  DIFF {0} old={1} new={2} first={3}' -f $tag, $a.Count, $b.Count, $first)
    for ($i = [Math]::Max(0, $first - 1); $i -le $first + 1; $i++) {
        if ($i -lt $a.Count) { Write-Output ('     old: ' + (Mask $a[$i])) }
        if ($i -lt $b.Count) { Write-Output ('     new: ' + (Mask $b[$i])) }
    }
}
function Read-Seen([string]$file) {
    if (-not (Test-Path -LiteralPath $file)) { return , @() }
    $j = [IO.File]::ReadAllText($file, [Text.Encoding]::UTF8) | ConvertFrom-Json
    return , @(@($j.people) | Where-Object { $_ })
}
function Seen-Lines([string]$dir) { return , @(& $Cli people --dir $dir 2>&1 | Where-Object { $_ -like 'S *' }) }

$Here = $Old
. (Join-Path $Old 'lib\blacklist.ps1')
try {
    foreach ($dir in Get-ChildItem -LiteralPath $Shots -Directory | Sort-Object Name) {
        if ($Only.Count -gt 0 -and $Only -notcontains $dir.Name) { continue }
        $dungeon = 'haesingung'; if ($Dungeons.ContainsKey($dir.Name)) { $dungeon = [string]$Dungeons[$dir.Name] }
        $frames = $dir.FullName
        Write-Output ('== ' + $dir.Name)

        # 1) · 2) 블랙리스트 없이 한 번씩: 기록과 「최근 만난 사람」
        Clean-Old -Black; Reset-New -Black
        $ol = Join-Path $logs ($dir.Name + '.seen.old.log'); $nl = Join-Path $logs ($dir.Name + '.seen.new.log')
        Run-Old $frames $dungeon 900 $ol
        Run-New $frames $dungeon 900 $nl
        Compare-Logs 'seen c900' $ol $nl
        $os = Read-Seen (Join-Path $Old 'seen.json'); $ns = Read-Seen (Join-Path $new 'seen.json')
        $oldLines = Seen-Lines $Old; $newLines = Seen-Lines $new
        $readable = @($oldLines | Where-Object { $_ -match ' sig=\S+\.png:[0-9a-f]' }).Count
        $sameLine = 0; $sameRead = 0; $withText = 0
        for ($i = 0; $i -lt [Math]::Min($os.Count, $ns.Count); $i++) {
            if ($i -lt $oldLines.Count -and $i -lt $newLines.Count -and $oldLines[$i] -ceq $newLines[$i]) { $sameLine++ }
            if ([string]$os[$i].read) { $withText++ }
            if ([string]$os[$i].read -ceq [string]$ns[$i].read) { $sameRead++ }
        }
        $verdict = 'SAME'
        if ($os.Count -ne $ns.Count -or $sameLine -ne $os.Count -or (-not $NoOcr -and $sameRead -ne $os.Count)) { $verdict = 'DIFF'; $script:Diff++ } else { $script:Same++ }
        Write-Output ('  {0} 최근 만난 사람: PowerShell 판 {1}명 (글자 읽힌 사람 {2} · 새 판이 읽어 낸 이름 그림 {3}) · 새 판 {4}명 · 때 · 그림까지 같은 사람 {5} · 읽은 글자가 같은 사람 {6}' -f `
            $verdict, $os.Count, $withText, $readable, $ns.Count, $sameLine, $sameRead)

        # 3) 이름 그림으로 블랙리스트
        $pick = $null; foreach ($s in $os) { if ($s.sig) { $pick = $s; break } }
        if (-not $pick) { Write-Output '  (그림 있는 사람이 없어서 블랙리스트 확인은 건너뜀)' }
        else {
            Add-BlackFromSeen $pick
            Copy-Black
            $b = @(& $Cli people --dir $new 2>&1 | Where-Object { $_ -like 'B *' })
            Write-Output ('  블랙리스트(이름 그림): 새 판이 읽은 것 ' + (($b | ForEach-Object { $_ -replace 'id=\S+', 'id=*' -replace 'from=\S+', 'from=*' }) -join ' | '))
            foreach ($cap in 0, 900) {
                Clean-Old; Reset-New
                $ol = Join-Path $logs ('{0}.pic.c{1}.old.log' -f $dir.Name, $cap); $nl = Join-Path $logs ('{0}.pic.c{1}.new.log' -f $dir.Name, $cap)
                Run-Old $frames $dungeon $cap $ol
                Run-New $frames $dungeon $cap $nl
                Compare-Logs ('그림 c{0}' -f $cap) $ol $nl
            }
        }

        # 4) 적어 넣은 이름으로 블랙리스트 (글자 읽기가 있어야 맞는다)
        if (-not $NoOcr) {
            $named = $null; foreach ($s in $os) { if (([string]$s.read).Length -ge 2) { $named = $s; break } }
            if (-not $named) { Write-Output '  (글자가 읽힌 사람이 없어서 이름 블랙리스트 확인은 건너뜀)' }
            else {
                Clean-Old -Black
                $null = Add-BlackName ([string]$named.read)
                Copy-Black
                foreach ($cap in 0, 900) {
                    Clean-Old; Reset-New
                    $ol = Join-Path $logs ('{0}.name.c{1}.old.log' -f $dir.Name, $cap); $nl = Join-Path $logs ('{0}.name.c{1}.new.log' -f $dir.Name, $cap)
                    Run-Old $frames $dungeon $cap $ol
                    Run-New $frames $dungeon $cap $nl
                    Compare-Logs ('이름 c{0}' -f $cap) $ol $nl
                }
            }
        }
    }
} finally {
    # 닉네임이 든 것은 남기지 않는다
    Clean-Old -Black
    foreach ($d in $new, $logs) { if (Test-Path -LiteralPath $d) { Remove-Item -LiteralPath $d -Recurse -Force } }
}
Write-Output ('TOTAL same={0} diff={1}' -f $script:Same, $script:Diff)
if ($script:Diff -gt 0) { exit 1 }
# 하나도 안 돌았으면 통과가 아니다 (-Only 가 아무 폴더도 못 고른 것)
if ($script:Same -eq 0) { Write-Output '아무것도 돌지 않았어요 (-Only 를 확인해 주세요)'; exit 2 }
