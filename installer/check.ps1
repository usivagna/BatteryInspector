# Installs, starts, updates and removes the app the way people do, and stops at the first thing that isn't right.
# The release workflow runs this on an x64 and an Arm64 PC before it publishes anything.
#
#   .\installer\check.ps1 publish\BatteryInspector-1.2.0-setup.exe -Machine Amd64
#
# Don't run it on a PC where you use the app, because it removes the app and its settings.

param(
    [Parameter(Mandatory)] [string] $Setup,
    [Parameter(Mandatory)] [ValidateSet('Amd64', 'Arm64')] [string] $Machine
)

$ErrorActionPreference = 'Stop'
$folder = "$env:LOCALAPPDATA\Programs\Battery Inspector"
$exe = "$folder\BatteryInspector.exe"
$data = "$env:LOCALAPPDATA\BatteryInspector"
$shortcut = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Battery Inspector.lnk"
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$silent = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART'

Add-Type -Namespace Native -Name Window -MemberDefinition '
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string type, string title);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);'

function Check([string] $what, [bool] $isRight) {
    if (-not $isRight) { throw "Not right: $what" }
    "OK  $what"
}

function Wait-For([scriptblock] $condition, [int] $seconds = 60) {
    $giveUp = (Get-Date).AddSeconds($seconds)
    while (-not (& $condition) -and (Get-Date) -lt $giveUp) { Start-Sleep -Milliseconds 250 }
    [bool](& $condition)
}

function Get-App { @(Get-Process BatteryInspector -ErrorAction SilentlyContinue) }
function Get-Icon { [Native.Window]::FindWindow('BatteryInspector.Tray', [NullString]::Value) }
function Get-StartEntry { (Get-ItemProperty $runKey -ErrorAction SilentlyContinue).BatteryInspector }

function Install([string] $options = '') {
    # Not -Wait, because that also waits for the app when setup starts it again.
    $process = Start-Process $Setup "$silent /LOG=`"$env:TEMP\setup.log`" $options" -PassThru
    $null = $process.Handle
    $process.WaitForExit()
    if ($process.ExitCode) { Get-Content "$env:TEMP\setup.log" | Select-Object -Last 40 }
    Check 'setup finishes' ($process.ExitCode -eq 0)
}

if ((Test-Path $folder) -or (Get-App)) { throw 'Battery Inspector is already on this PC.' }

'--- Install'
Install
$header = [Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead($exe))
$installed = $header.PEHeaders.CoffHeader.Machine
$header.Dispose()
Check "it is the $Machine version" ($installed -eq $Machine)
Check 'it is in the Start menu' (Test-Path $shortcut)
Check 'it starts at sign-in' ((Get-StartEntry) -eq "`"$exe`" --tray")
Check 'nothing for developers comes along' (-not (Get-ChildItem $folder -Recurse -Filter *.pdb))

'--- Start as an icon'
$app = Start-Process $exe '--tray' -PassThru
Check 'the icon starts' (Wait-For { (Get-Icon) -ne 0 })
Start-Sleep 3
$app.Refresh()
Check 'it keeps running' (-not $app.HasExited)
"    {0:n1} MB of memory" -f ($app.PrivateMemorySize64 / 1MB)

'--- Click the icon'
[void][Native.Window]::PostMessage((Get-Icon), 0x8001, [IntPtr]::Zero, [IntPtr]0x400)
Check 'the flyout opens' (Wait-For { $app.Refresh(); $app.MainWindowTitle -eq 'Battery Inspector' })

'--- Start it again'
$second = Start-Process $exe -PassThru
Check 'the second copy leaves' ($second.WaitForExit(20000))
Start-Sleep 5
$app.Refresh()
Check 'the first one shows its window' ($app.MainWindowTitle -eq 'Battery Inspector' -and (Get-App).Count -eq 1)
"    {0:n1} MB of memory" -f ($app.PrivateMemorySize64 / 1MB)

'--- Update while it runs'
Remove-ItemProperty $runKey BatteryInspector
Install
Check 'the old copy is gone' (Wait-For { $app.HasExited } 5)
Check 'the icon is back' (Wait-For { (Get-Icon) -ne 0 })
Check 'it still does not start at sign-in for someone who turned that off' (-not (Get-StartEntry))

'--- Remove while it runs'
Set-ItemProperty $runKey BatteryInspector "`"$exe`" --tray"
Check 'there is something to clean up' (Test-Path $data)
Start-Process "$folder\unins000.exe" $silent -Wait
Check 'the app is closed' (Wait-For { -not (Get-App) } 10)
Check 'its folder is gone' (Wait-For { -not (Test-Path $folder) } 10)
Check 'its settings are gone' (-not (Test-Path $data))
Check 'its Start menu entry is gone' (-not (Test-Path $shortcut))
Check 'it no longer starts at sign-in' (-not (Get-StartEntry))
