[CmdletBinding()]
param([switch]$Test)

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'The 64-bit .NET Framework C# compiler is required.'
}
Push-Location -LiteralPath $PSScriptRoot
try {
    New-Item -ItemType Directory -Path 'bin' -Force | Out-Null
    $payload = 'payload\SixPlayers-0.2.1.zip'
    if ((Get-FileHash -LiteralPath $payload -Algorithm SHA256).Hash -ne '85EB428E19FBDDB9A6C5B62FD1427B4F4AA033329C300E00B9AE6272B52EDE59') {
        throw 'The bundled Six Players package failed its integrity check.'
    }
    $options = @(
        '/nologo', '/platform:x64', '/optimize+', '/codepage:65001', '/debug-',
        '/r:System.IO.Compression.dll', '/r:System.Xaml.dll',
        "/r:$framework\WPF\PresentationCore.dll", "/r:$framework\WPF\PresentationFramework.dll",
        "/r:$framework\WPF\WindowsBase.dll", '/resource:src\Panel.xaml,Panel.xaml',
        "/resource:$payload,SixPlayers.zip"
    )
    $sources = @('src\Game.cs','src\Mods.cs','src\Setup.cs','src\App.cs')
    $exe = 'bin\Dumpster-Gang-Max-Player-Mod.exe'
    & $compiler /target:winexe /win32icon:src\Raccoon.ico /win32manifest:src\app.manifest "/out:$exe" @options @sources
    if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
    Get-FileHash -LiteralPath $exe -Algorithm SHA256
    if ($Test) {
        & $compiler /target:exe /main:SixPlayers.Tests /out:bin\Tests.exe @options @sources tests\Tests.cs
        if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
        & '.\bin\Tests.exe'
        if ($LASTEXITCODE -ne 0) { throw 'One or more tests failed.' }
    }
} finally {
    Pop-Location
}
