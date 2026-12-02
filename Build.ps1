param([switch]$Launch)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'The built-in Windows C# compiler was not found.'
}

$framework = Split-Path -Parent $compiler

function Find-FrameworkReference([string]$Name) {
    $directPath = Join-Path $framework $Name
    if (Test-Path -LiteralPath $directPath) {
        return $directPath
    }

    $gacPath = Get-ChildItem -LiteralPath (Join-Path $env:WINDIR 'Microsoft.NET\assembly') -Recurse -Filter $Name -ErrorAction SilentlyContinue |
        Select-Object -First 1 -ExpandProperty FullName
    if ($gacPath) {
        return $gacPath
    }

    throw "Required Windows framework assembly not found: $Name"
}

$references = @(
    (Find-FrameworkReference 'System.dll'),
    (Find-FrameworkReference 'System.Core.dll'),
    (Find-FrameworkReference 'System.Drawing.dll'),
    (Find-FrameworkReference 'System.Xaml.dll'),
    (Find-FrameworkReference 'System.Windows.Forms.dll'),
    (Find-FrameworkReference 'WindowsBase.dll'),
    (Find-FrameworkReference 'PresentationCore.dll'),
    (Find-FrameworkReference 'PresentationFramework.dll')
)

$arguments = @('/nologo', '/target:winexe', '/optimize+', '/platform:x64', ('/out:' + (Join-Path $PSScriptRoot 'MCArcticFoxPet-Deluxe.exe')))
foreach ($reference in $references) {
    $arguments += '/reference:' + $reference
}
$arguments += Join-Path $PSScriptRoot 'ArcticFoxPet.cs'

$arguments += Join-Path $PSScriptRoot 'FoxModel.cs'
& $compiler $arguments
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE."
}

Write-Host 'Built MCArcticFoxPet-Deluxe.exe with the articulated 3D fox.' -ForegroundColor Green

if ($Launch) {
    Start-Process -FilePath (Join-Path $PSScriptRoot 'MCArcticFoxPet-Deluxe.exe') -WindowStyle Hidden
}
