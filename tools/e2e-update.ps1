<#
끝에서 끝까지 시험: 지난 버전을 Setup.exe 로 깔고 → 업데이트 알림 창이 뜨는지 → 「지금 업데이트」 를 눌러
가장 새 버전으로 바뀌어 다시 켜지는지 → 설정이 남는지 → 지우면 깨끗이 지워지고 설정만 남는지.

실제로 깔고 창을 띄우므로 깃허브 빌드 컴퓨터에서 돌린다 (.github/workflows/e2e-update.yml).
내 컴퓨터에서 돌리면 진짜로 깔린다.

    pwsh tools/e2e-update.ps1 -From 0.0.3

-BlockApi: 앱을 켜기 전에 GitHub API 로 가는 길을 막는다 (API 가 답을 안 해 줄 때 릴리스 파일 주소로
넘어가는지 보려고). hosts 파일을 고치므로 빌드 컴퓨터에서만 된다.
#>
param(
    [Parameter(Mandatory)][string]$From,
    [switch]$BlockApi,
    [string]$Repo = $env:GITHUB_REPOSITORY,
    [string]$ShotDir = 'shots'
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing

function Save-Shot([string]$Name) {
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bitmap = New-Object System.Drawing.Bitmap $screen.Width, $screen.Height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen($screen.Location, [System.Drawing.Point]::Empty, $screen.Size)
    New-Item -ItemType Directory -Force $ShotDir | Out-Null
    $bitmap.Save((Join-Path (Resolve-Path $ShotDir) "$Name.png"))
    $graphics.Dispose(); $bitmap.Dispose()
}

function Wait-Until([scriptblock]$Test, [int]$Seconds, [string]$What) {
    $end = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $end) {
        $result = & $Test
        if ($result) { return $result }
        Start-Sleep -Milliseconds 500
    }
    Save-Shot 'failed'
    throw "기다렸지만 안 됐어요 ($Seconds 초): $What"
}

# 창이 떠 있는 앱 프로세스
function Get-App {
    Get-Process SxsHelper -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
}

# 창 안의 부품을 이름(x:Name)으로 찾는다. 안 보이는 부품은 없는 것으로 나온다
function Find-Part([string]$Id) {
    $app = Get-App
    if (-not $app) { return $null }
    try {
        $window = [System.Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
        $byId = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::AutomationIdProperty), $Id
        return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byId)
    } catch { return $null }     # 창이 막 닫히는 중
}

function Get-PartText([string]$Id) {
    $part = Find-Part $Id
    if ($part) { $part.Current.Name }
}

# 창에 보이는 지금 버전. 0.1.0 부터는 「설정」 화면에 있어서, 안 보이면 왼쪽 메뉴의 「설정」 을 눌러 연다
# 0.12.0 부터는 키가 없으면 키 화면으로 잠겨서 설정 화면이 안 열린다 → 위의 「…버전으로 업데이트했어요」 알림에서 읽는다
function Get-ShownVersion {
    $text = Get-PartText 'VersionText'
    if ($text) { return $text }
    $key = Find-Part 'KeyBox'
    if ($key -and -not $key.Current.IsOffscreen) {
        $banner = Get-PartText 'UpdatedText'
        if ($banner -match '(\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?)') { return $Matches[1] }
        return $null
    }
    $nav = Find-Part 'NavSettings'
    if (-not $nav) { return $null }
    try { $nav.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select() } catch { return $null }
    Start-Sleep -Milliseconds 300
    Get-PartText 'VersionText'
}

$latest = (gh release view -R $Repo --json tagName --jq .tagName).TrimStart('v')
if ($latest -eq $From) { throw "v$From 이 가장 새 버전이에요. 그보다 앞 버전을 넣어 주세요" }
"시험: $From 을 깔고 → $latest 로 업데이트"

# 1. 설치 파일을 받아 조용히 깐다
gh release download "v$From" -R $Repo -p 'SxsHelper-win-Setup.exe' -D setup
if ($BlockApi) {
    if ($env:GITHUB_ACTIONS -ne 'true') { throw '-BlockApi 는 빌드 컴퓨터에서만 써요 (hosts 파일을 고쳐요)' }
    Add-Content (Join-Path $env:SystemRoot 'System32\drivers\etc\hosts') "`n127.0.0.1 api.github.com"
    ipconfig /flushdns | Out-Null
    'GitHub API 로 가는 길을 막았어요 (api.github.com → 127.0.0.1)'
}
$setup = Start-Process setup/SxsHelper-win-Setup.exe -ArgumentList '--silent' -PassThru
if (-not $setup.WaitForExit(180000)) { throw '설치가 3분 안에 끝나지 않았어요' }
if ($setup.ExitCode -ne 0) { throw "설치가 $($setup.ExitCode) 로 끝났어요" }

$root = Join-Path $env:LOCALAPPDATA 'SxsHelper'
'--- 깔린 곳'; Get-ChildItem $root | ForEach-Object { '{0,-40} {1}' -f $_.Name, $_.Length }
if (-not (Test-Path (Join-Path $root 'current\SxsHelper.exe'))) { throw "깔린 곳에 앱이 없어요: $root" }

$links = @([Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs')) |
    ForEach-Object { Get-ChildItem $_ -Filter *.lnk -Recurse -ErrorAction SilentlyContinue } |
    Where-Object { $_.Name -like '*Staff*' -or $_.Name -like '*스태프*' }
'--- 바로가기'; $links | ForEach-Object { $_.FullName }
if (@($links).Count -lt 2) { throw '바탕 화면 · 시작 메뉴 바로가기가 둘 다 있어야 해요' }

$entry = Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall' -ErrorAction SilentlyContinue |
    ForEach-Object { Get-ItemProperty $_.PSPath } | Where-Object { $_.InstallLocation -like "$root*" } | Select-Object -First 1
'--- 설치된 앱 목록'; if ($entry) { "$($entry.DisplayName) $($entry.DisplayVersion)" }
if (-not $entry) { throw '설치된 앱 목록(제거 항목)에 없어요' }

# 2. 조용히 깔면 앱이 스스로 켜지지 않는다 → 바탕 화면 바로가기를 눌러 켠다
if (-not (Get-App)) { Start-Process ($links | Where-Object { $_.DirectoryName -eq [Environment]::GetFolderPath('Desktop') } | Select-Object -First 1).FullName }
Wait-Until { Get-App } 30 '바로가기로 앱이 켜짐' | Out-Null
$shown = Wait-Until { Get-ShownVersion } 20 '창에 지금 버전이 보임'
if ($shown -ne $From) { throw "창의 버전이 $From 이 아니에요: $shown" }

# 3. 켜지면서 새 버전을 찾고 알림 창을 띄운다
$meta = Wait-Until { Get-PartText 'SheetMeta' } 60 '업데이트 알림 창이 뜸'
"알림 창: $(Get-PartText 'SheetTitle') · $meta"
if ($meta -notlike "$From*$latest*") { throw "알림 창에 $From → $latest 가 안 보여요: $meta" }
Start-Sleep -Milliseconds 600      # 뜨는 움직임이 끝난 뒤에 찍는다
Save-Shot '1-offer'

# 4. 「지금 업데이트」 를 누른다
$button = Find-Part 'SheetPrimary'
if (-not $button) { throw '「지금 업데이트」 단추를 못 찾았어요' }
$oldId = (Get-App).Id
$button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 300
Save-Shot '2-after-click'

# 5. 받아서 바꿔 끼우고, 새 버전으로 다시 켜진다
Wait-Until { $app = Get-App; $app -and $app.Id -ne $oldId -and (Get-ShownVersion) -eq $latest } 180 "$latest 로 다시 켜짐" | Out-Null
Start-Sleep -Seconds 2
Save-Shot '3-updated'
$banner = Get-PartText 'UpdatedText'
"다시 켜진 뒤: 버전 $(Get-ShownVersion) · 알림 '$banner' · 상태 '$(Get-PartText 'StatusText')'"
if (-not $banner -or $banner -notlike "*$latest*") { throw '「업데이트했어요」 알림이 안 보여요' }
if (Find-Part 'SheetMeta') { throw '업데이트한 뒤에도 알림 창이 떠 있어요' }
# 키가 있는 판(0.12.0 부터)은 키 없이 켜면 키 화면으로 잠겨 있어야 한다
$keyBox = Find-Part 'KeyBox'
if ($keyBox -and -not $keyBox.Current.IsOffscreen) {
    $nav = Find-Part 'NavDungeon'
    "키 화면으로 잠김 · 메뉴 $(if ($nav -and -not $nav.Current.IsEnabled) { '잠김' } else { '열림' })"
    if ($nav -and $nav.Current.IsEnabled) { throw '키 화면인데 메뉴가 열려 있어요' }
}

# 6. 설정 파일이 남아 있고, 새 버전을 적어 뒀다
$settingsFile = Join-Path $env:APPDATA 'SxsHelper\settings.json'
'--- 설정 파일'; Get-Content $settingsFile
$settings = Get-Content $settingsFile -Raw | ConvertFrom-Json
if ($settings.lastRunVersion -ne $latest) { throw "설정에 적힌 버전이 $latest 가 아니에요: $($settings.lastRunVersion)" }

'--- 업데이트 기록 (끝부분)'
Get-Content (Join-Path $env:LOCALAPPDATA 'velopack\velopack_SxsHelper.log') -ErrorAction SilentlyContinue |
    Where-Object { $_ -match 'delta|full|Downloading|applied successfully|WARN|ERROR|Unable|fall' } |
    ForEach-Object { if ($_.Length -gt 230) { $_.Substring(0, 230) } else { $_ } } | Select-Object -Last 30

Get-Process SxsHelper -ErrorAction SilentlyContinue | Stop-Process -Force

# 7. 지우기: 「설치된 앱」 목록에 적힌 조용히 지우는 명령을 그대로 쓴다
$entry = Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall' |
    ForEach-Object { Get-ItemProperty $_.PSPath } | Where-Object { $_.InstallLocation -like "$root*" } | Select-Object -First 1
"--- 지우기: $($entry.QuietUninstallString)"
$uninstall = Start-Process cmd.exe -ArgumentList '/c', $entry.QuietUninstallString -PassThru
if (-not $uninstall.WaitForExit(120000)) { throw '지우기가 2분 안에 끝나지 않았어요' }
Wait-Until { -not (Test-Path (Join-Path $root 'current')) } 60 '프로그램 폴더가 지워짐' | Out-Null
$leftLinks = @([Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs')) |
    ForEach-Object { Get-ChildItem $_ -Filter *.lnk -Recurse -ErrorAction SilentlyContinue } | Where-Object { $_.Name -like '*Staff*' }
if ($leftLinks) { $leftLinks | ForEach-Object { $_.FullName }; throw '지운 뒤에도 바로가기가 남아 있어요' }
$leftEntry = Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall' -ErrorAction SilentlyContinue |
    ForEach-Object { Get-ItemProperty $_.PSPath } | Where-Object { $_.InstallLocation -like "$root*" }
if ($leftEntry) { throw '지운 뒤에도 설치된 앱 목록에 남아 있어요' }
if (-not (Test-Path $settingsFile)) { throw '지웠더니 설정 파일까지 없어졌어요' }
"지운 뒤: 프로그램 폴더 없음 · 바로가기 없음 · 설정 파일은 남음 ($settingsFile)"

"통과: $From → $latest"
