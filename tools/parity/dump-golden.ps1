# PowerShell 판(sxs-macro)이 저장 화면에서 내는 값을 그대로 적는다 — 새 판(C#)이 같은 값을 내는지 맞춰 볼 정답지.
#   powershell -File dump-golden.ps1 -Root <sxs-macro 폴더> -Out <정답지.txt> [-Shots <저장 화면 폴더>]
#   그다음: sxs-cli parity --golden <정답지.txt> --shots <저장 화면 폴더> --data <이 저장소의 data>
#   sxs-macro 폴더는 읽기만 한다 (아무것도 안 씀). 정답지에는 파일 이름 · 숫자 · 화면 이름만 적힌다.
#   저장 화면(찍은 화면 그대로)과 정답지는 저장소에 올리지 않는다 — 화면에 다른 사람 닉네임이 보인다.
param([Parameter(Mandatory)][string]$Root, [Parameter(Mandatory)][string]$Out, [string]$Shots = '')
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
$Here = $Root
if (-not $Shots) { $Shots = Join-Path $Here 'tests\shots' }
$Lib = Join-Path $Here 'lib'
. (Join-Path $Lib 'vision.ps1')
. (Join-Path $Lib 'screens.ps1')
. (Join-Path $Lib 'navigate.ps1')
$inv = [Globalization.CultureInfo]::InvariantCulture
function Num17([double]$v) { return $v.ToString('G17', $inv) }
function BoxText($b) { if ($null -eq $b) { return '' }; if ($b -is [string]) { return [string]$b }; return ((@($b) | ForEach-Object { [int]$_ }) -join ',') }
$L = New-Object System.Collections.Generic.List[string]
$L.Add('# sxs golden v3')
$defs = @((Get-DungeonDefs $Here).List)
$cfgs = @()
foreach ($dgn in $defs) { foreach ($dfn in 'normal', 'hard') { foreach ($opn in '', 'claim') {
    $oo = @(); if ($opn) { $oo = @($opn) }
    $e = Import-Screens $Here $dgn.Id $dfn $oo
    if ($e) { throw $e }
    $on = '-'; if ($opn) { $on = $opn }
    $L.Add(('TABLE {0}/{1}/{2}' -f $dgn.Id, $dfn, $on))
    $keys = [string[]]@($Pos.Keys); [Array]::Sort($keys, [StringComparer]::Ordinal)
    foreach ($k in $keys) { $sc = ''; if ($Scan.ContainsKey($k)) { $sc = ($Scan[$k] -join ',') }; $L.Add(('P {0} {1},{2} {3}x{4} scan={5}' -f $k, $Pos[$k][0], $Pos[$k][1], $T[$k].Width, $T[$k].Height, $sc)) }
    $L.Add('LISTAREA ' + ($ListArea -join ','))
    $L.Add(('DS title={0} prev={1} next={2}' -f (BoxText $DungeonScreen.TitleAt), (BoxText $DungeonScreen.Prev), (BoxText $DungeonScreen.Next)))
    $i = 0
    foreach ($c in $Combos) { $L.Add(('COMBO {0} {1}:{2} order={3} tab={4} size={5}x{6} name={7} · {8}' -f $i, $c.Dungeon, $c.Difficulty, $c.Order, (BoxText $c.Tab), $c.Tpl.Width, $c.Tpl.Height, $c.DungeonName, $c.DiffName)); $i++ }
    $L.Add(('TARGET {0}:{1}' -f $Target.Dungeon, $Target.Difficulty))
    $i = 0
    foreach ($s in $States) {
        $L.Add(('ROW {0} | {1} | need={2} | do={3} | tap={4} | tapref={5} | via={6} | after={7} | rest={8} | dawdle={9} | decline={10} | partner={11} | claim={12} | say={13}' -f $i, $s.Name, ($s.Need -join ','), $s.Do, (BoxText $s.Tap), $s.TapRef, $s.Via, $s.After, [int]$s.Rest, [int]$s.Dawdle, (BoxText $s.Decline), [int]$s.Partner, (BoxText $s.Claim), $s.Say)); $i++
    }
    # 던전 화면에서 다음 한 걸음: 제목마다 (맨 끝은 모르는 제목)
    foreach ($c in (@($Combos) + @($null))) {
        $sp = Get-DungeonStep $c
        $cn = '-'; if ($c) { $cn = $c.Dungeon + ':' + $c.Difficulty }
        $L.Add(('STEP {0} kind={1} box={2} say={3}' -f $cn, $sp.Kind, (BoxText $sp.Box), $sp.Say))
    }
    if ($dfn -eq 'hard') { $cfgs += @{ Key = ('{0}/{1}' -f $dgn.Id, $on); States = $States; Pos = $Pos; T = $T; Scan = $Scan; ListArea = $ListArea } }
} } }
# 화면 지도 (sxs-macro 에 있으면): 보는 순서대로 화면마다 한 줄 · 모든 화면 쌍의 길 (같은 화면 = · 길 없음 -)
$atlasOps = @()
$atlasLib = Join-Path $Lib 'atlas.ps1'
$hasAtlas = (Test-Path -LiteralPath $atlasLib) -and (Test-Path -LiteralPath (Join-Path $Here 'atlas'))
if ($hasAtlas) {
    . $atlasLib
    $e = Import-Atlas $Here
    if ($e) { throw $e }
    $zoneNames = Get-AtlasNames $Here
    function StepText($st) { if ($st.Tap) { return ('tap:{0},{1}>{2}' -f [int]$st.Tap[0], [int]$st.Tap[1], $st.To) }; return ('key:{0}>{1}' -f [int]$st.Key, $st.To) }
    $i = 0
    foreach ($s in $script:AtlasScreens) {
        $need = (@($s.Need | ForEach-Object { '{0}@{1},{2}:{3}x{4}' -f $_.File, $_.X, $_.Y, $_.Tpl.Width, $_.Tpl.Height }) -join ';')
        $back = ''
        if ($s.Back -and $s.Back.To) {
            if ($s.Back.Tap) { $back = StepText @{ Tap = @($s.Back.Tap); To = [string]$s.Back.To } }
            elseif ($s.Back.Key) { $back = StepText @{ Key = [int]$s.Back.Key; To = [string]$s.Back.To } }
        }
        $links = ''
        if ($s.Links) { $links = (@($s.Links.Keys | Sort-Object | ForEach-Object { '{0}:{1},{2}' -f $_, [int]$s.Links[$_][0], [int]$s.Links[$_][1] }) -join ';') }
        $L.Add(('ATLAS {0} | {1} | {2} | zone={3} | zonename={4} | layer={5} | need={6} | back={7} | links={8} | note={9}' -f $i, $s.Id, $s.Name, $s.Zone, $zoneNames[$s.Id].ZoneName, $s.Layer, $need, $back, $links, $s.Note)); $i++
        $pn = 0
        foreach ($nd in $s.Need) { $atlasOps += @{ Key = ('atlas:{0}:{1}' -f $s.Id, $pn); Rel = ('atlas/ref/' + $nd.File); Tpl = $nd.Tpl; X = $nd.X; Y = $nd.Y }; $pn++ }
    }
    foreach ($sa in $script:AtlasScreens) { foreach ($sb in $script:AtlasScreens) {
        $route = Get-AtlasRoute $sa.Id $sb.Id
        $rt = '-'
        if ($null -ne $route) { if (@($route).Count -eq 0) { $rt = '=' } else { $rt = (@($route | ForEach-Object { StepText $_ }) -join ';') } }
        $L.Add(('ROUTE {0} {1} {2}' -f $sa.Id, $sb.Id, $rt))
    } }
}
# 판정에 쓰는 그림 전부를 정해진 자리에서 (고른 던전과 상관없이)
$common = Import-PowerShellDataFile -LiteralPath (Join-Path $Here 'screens\common.psd1')
$dops = @(); $yops = @()
$ck = [string[]]@($common.Refs.Keys); [Array]::Sort($ck, [StringComparer]::Ordinal)
foreach ($k in $ck) { $dops += @{ Key = $k; Rel = ('ref/' + $common.Refs[$k].File); Tpl = (New-Object Drawing.Bitmap (Join-Path $Here ('ref\' + $common.Refs[$k].File))); X = [int]$common.Refs[$k].At[0]; Y = [int]$common.Refs[$k].At[1] } }
$la = $common.ListArea; $ta = $common.DungeonScreen.TitleAt
foreach ($dgn in $defs) {
    $rel = ('dungeons/{0}/ref/{1}' -f $dgn.Id, $dgn.Def.Card.File)
    $tp = New-Object Drawing.Bitmap (Join-Path $dgn.Dir ('ref\' + $dgn.Def.Card.File))
    $dops += @{ Key = ('card:' + $dgn.Id); Rel = $rel; Tpl = $tp; X = [int]$dgn.Def.Card.At[0]; Y = [int]$dgn.Def.Card.At[1] }
    $yops += @{ Key = ('card:' + $dgn.Id); Rel = $rel; Tpl = $tp; X = [int]$dgn.Def.Card.At[0]; Y0 = [int]$la[0]; Y1 = ([int]$la[1] - $tp.Height) }
    foreach ($df in @($dgn.Def.Difficulties | Where-Object { $_ })) {
        $dops += @{ Key = ('title:{0}:{1}' -f $dgn.Id, $df.Id); Rel = ('dungeons/{0}/ref/{1}' -f $dgn.Id, $df.Title); Tpl = (New-Object Drawing.Bitmap (Join-Path $dgn.Dir ('ref\' + $df.Title))); X = [int]$ta[0]; Y = [int]$ta[1] }
    }
}
$files = @(Get-ChildItem $Shots -Recurse -Filter *.png | Sort-Object FullName)
$sw = [Diagnostics.Stopwatch]::StartNew()
foreach ($f in $files) {
    $rel = $f.FullName.Substring($Shots.Length + 1).Replace('\', '/')
    $b0 = [Drawing.Image]::FromFile($f.FullName); $bmp = New-Object Drawing.Bitmap $b0; $b0.Dispose()
    $L.Add(('F {0} {1}x{2}' -f $rel, $bmp.Width, $bmp.Height))
    foreach ($op in $dops) { $L.Add(('D {0} {1} {2},{3} {4}' -f $op.Key, $op.Rel, $op.X, $op.Y, (Num17 ([SxsMatch]::Diff($bmp, $op.Tpl, $op.X, $op.Y))))) }
    foreach ($op in $yops) { $L.Add(('Y {0} {1} {2} {3},{4} {5} {6}' -f $op.Key, $op.Rel, $op.X, $op.Y0, $op.Y1, $Thr, [SxsMatch]::FindY($bmp, $op.Tpl, $op.X, $op.Y0, $op.Y1, $Thr))) }
    if ($bmp.Width -ge 850 -and $bmp.Height -ge 1200) {
        $cl = [SxsMatch]::Clusters($bmp, (New-Object Drawing.Rectangle 100, 560, 750, 640), 204, 207, 103, 28, 6, 8)
        $L.Add('C 100,560,750,640 204,207,103 28 6 8 ' + (@($cl | ForEach-Object { '{0}:{1}:{2}' -f $_[0], $_[1], $_[2] }) -join ';'))
        $L.Add('LB ' + (BoxText (Get-LobbyBox $bmp)))
    }
    $L.Add('H ' + (@($ThumbSlots | ForEach-Object { Num17 ([SxsMatch]::Diff($bmp, $ThumbTpl, $_[0], $_[1])) }) -join ' '))
    $tb = Get-ThumbBoxes $bmp
    $L.Add('TB ' + (@($tb | ForEach-Object { $_ -join ',' }) -join ';'))
    foreach ($cf in $cfgs) {
        $States = $cf.States; $Pos = $cf.Pos; $T = $cf.T; $Scan = $cf.Scan; $ListArea = $cf.ListArea
        $st = Find-State $bmp
        if ($st) { $L.Add(('S {0} {1} dy={2} tapbox={3}' -f $cf.Key, $st.Name, [int]$st.Dy, (BoxText (Get-TapBox $st)))) } else { $L.Add(('S {0} - dy=0 tapbox=' -f $cf.Key)) }
    }
    foreach ($op in $atlasOps) { $L.Add(('D {0} {1} {2},{3} {4}' -f $op.Key, $op.Rel, $op.X, $op.Y, (Num17 ([SxsMatch]::Diff($bmp, $op.Tpl, $op.X, $op.Y))))) }
    if ($hasAtlas) { $hit = Find-Screen $bmp; $an = '-'; if ($hit) { $an = $hit.Id }; $L.Add('A ' + $an) }
    $c = Find-Combo $bmp
    $cn = '-'; if ($c) { $cn = $c.Dungeon + ':' + $c.Difficulty }
    $L.Add('K ' + $cn)
    $bmp.Dispose()
}
$null = New-Item -ItemType Directory -Force (Split-Path $Out)
[IO.File]::WriteAllLines($Out, $L, (New-Object Text.UTF8Encoding $false))
$sizes = @($L | Where-Object { $_ -like 'F *' } | ForEach-Object { ($_ -split ' ')[-1] } | Group-Object | ForEach-Object { '{0}×{1}' -f $_.Name, $_.Count })
Write-Host ('frames {0} · lines {1} · {2:N0}s · sizes {3}' -f $files.Count, $L.Count, $sw.Elapsed.TotalSeconds, ($sizes -join ' '))
