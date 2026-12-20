# Run after a Release build of both the installer and Shift.Tests.
# Do not run this integration check on an existing installed copy.
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$binary = Join-Path $project 'bin\Release\net48\Shift.exe'
$version = (Get-Item -LiteralPath $binary).VersionInfo
$name = 'Shift-Setup-{0}.{1}.{2}.exe' -f $version.FileMajorPart,$version.FileMinorPart,$version.FileBuildPart
$installer = (Resolve-Path -LiteralPath (Join-Path $project "dist\$name")).Path
$tests = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'bin\Release\net48\Shift.Tests.exe')).Path
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{C6E27757-6E8F-40CA-A630-78CBB3D6B869}_is1'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Shift.lnk'
if ((Test-Path -LiteralPath $uninstallKey) -or (Test-Path -LiteralPath $shortcut) -or
    (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'Programs\Shift Keyboard'))) {
    throw 'An installed copy or shortcut already exists. Run the check in a clean Windows profile.'
}
$testRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'bin\install-tests'))
$trial = Join-Path $testRoot ([Guid]::NewGuid().ToString('N'))
$dir = Join-Path $trial 'Shift Test'
New-Item -ItemType Directory -Path $trial -Force | Out-Null
$exe = Join-Path $dir 'Shift.exe'
$state = Join-Path $dir 'Shift.install'
$remover = Join-Path $dir 'unins000.exe'
$run = [Microsoft.Win32.Registry]::GetValue('HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run','Shift',$null)
$common = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-'
function Invoke-ShiftSetupCheck([string]$file, [string]$options, [string]$step) {
    $log = Join-Path $trial "$step.log"
    $arguments = $common + ' /LOG="' + $log + '" ' + $options
    $process = Start-Process -FilePath $file -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
    if ($process.ExitCode -ne 0) {
        throw "$step failed with code $($process.ExitCode). See $log"
    }
    Write-Output "PASS $step"
}
function Install-ShiftTestCopy([string]$step) {
    Invoke-ShiftSetupCheck $installer ('/NOICONS /DIR="' + $dir + '"') $step
    if ((Get-FileHash -LiteralPath $binary).Hash -ne (Get-FileHash -LiteralPath $exe).Hash) {
        throw 'Installed binary does not match the tested application'
    }
    if ((Get-FileHash -LiteralPath (Join-Path $dir 'LICENSE.txt')).Hash -ne
        (Get-FileHash -LiteralPath (Join-Path $project 'LICENSE.txt')).Hash) { throw 'License mismatch' }
    if (-not (Test-Path -LiteralPath $uninstallKey)) { throw 'Uninstall entry missing' }
}
function Test-ShiftGuide([string]$expected) {
    if ((Get-Content -LiteralPath $state -Raw).Trim() -ne $expected) { throw "Expected $expected" }
    & $tests --installation-probe $dir $expected
    if ($LASTEXITCODE -ne 0) { throw "Guide test failed: $expected" }
    if ((Get-Content -LiteralPath $state -Raw).Trim() -ne 'seen') { throw 'Guide not acknowledged' }
}
function Uninstall-ShiftTestCopy([string]$step) {
    $path = (Resolve-Path -LiteralPath $remover).Path
    $location = (Get-ItemPropertyValue -LiteralPath $uninstallKey -Name InstallLocation).TrimEnd('\')
    if ($path -ne $remover -or $location -ne $dir -or
        -not $path.StartsWith($testRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Refusing to uninstall outside the unique trial directory'
    }
    Invoke-ShiftSetupCheck $path '' $step
    for ($i = 0; $i -lt 40 -and (Test-Path -LiteralPath $remover); $i++) { Start-Sleep -Milliseconds 100 }
    foreach ($item in @($state,$exe,$uninstallKey,$shortcut,$remover)) {
        if (Test-Path -LiteralPath $item) { throw "Remaining after uninstall: $item" }
    }
}
try {
    Install-ShiftTestCopy 'install'
    Test-ShiftGuide 'pending'
    Test-ShiftGuide 'seen'
    Install-ShiftTestCopy 'upgrade'
    Test-ShiftGuide 'seen'
    Uninstall-ShiftTestCopy 'uninstall'
    Install-ShiftTestCopy 'reinstall'
    Test-ShiftGuide 'pending'
    Test-ShiftGuide 'seen'
} finally {
    if ((Test-Path -LiteralPath $remover) -and (Test-Path -LiteralPath $uninstallKey)) {
        Uninstall-ShiftTestCopy 'cleanup'
    }
}
if ($run -ne [Microsoft.Win32.Registry]::GetValue('HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run','Shift',$null)) {
    throw 'The startup preference changed'
}
Write-Output "PASS Installer lifecycle. Logs: $trial"
