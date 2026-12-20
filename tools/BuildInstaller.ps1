param([string]$Compiler)
$ErrorActionPreference = 'Stop'
if (-not $Compiler) {
    $choices = @(
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
    )
    $Compiler = $choices | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (-not $Compiler) { throw 'Install Inno Setup 6.7 or pass -Compiler with the path to ISCC.exe.' }
Push-Location -LiteralPath (Join-Path $PSScriptRoot '..')
try {
    dotnet build .\Shift.csproj -c Release -p:UseSharedCompilation=false -p:NuGetAudit=false
    if ($LASTEXITCODE -ne 0) { throw 'Shift build failed' }
    & $Compiler '.\installer\Shift.iss'
    if ($LASTEXITCODE -ne 0) { throw 'ISCC failed' }
} finally { Pop-Location }
