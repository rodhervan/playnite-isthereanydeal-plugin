param(
    [string] $Playnite = "$HOME\AppData\Local\Playnite",
    [switch] $PackOnly
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$out = Join-Path $root "source\bin\Release"
if (!$PackOnly) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $ms = & $vswhere -latest -products "*" -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
    if (!$ms) { throw 'MSBuild Build Tools with WPF support required' }
    Push-Location $root
    try {
        git submodule update --init --recursive
        if ($LASTEXITCODE) { throw 'Could not fetch the pinned Playnite common project' }
        $pkg = Join-Path $root 'source\packages'
        $refs = Join-Path $pkg 'net48\build'
        if (!(Test-Path "$refs\.NETFramework\v4.8\mscorlib.dll")) {
            New-Item -ItemType Directory -Path $pkg -Force | Out-Null
            Invoke-WebRequest -UseBasicParsing -Uri 'https://api.nuget.org/v3-flatcontainer/microsoft.netframework.referenceassemblies.net48/1.0.3/microsoft.netframework.referenceassemblies.net48.1.0.3.nupkg' -OutFile "$pkg\ref48.zip"
            Expand-Archive -LiteralPath "$pkg\ref48.zip" -DestinationPath "$pkg\net48" -Force
        }
        & $ms source\IsThereAnyDeal.sln /nologo /v:minimal /t:Restore /p:RestorePackagesConfig=true /p:RestoreSources=https://api.nuget.org/v3/index.json
        if ($LASTEXITCODE) { throw 'Restore failed' }
        & $ms source\IsThereAnyDeal.sln /nologo /v:minimal /p:Configuration=Release /p:TargetFrameworkVersion=v4.8 /p:PostBuildEvent= "/p:TargetFrameworkRootPath=$refs\"
        if ($LASTEXITCODE) { throw 'Build failed' }
    } finally { Pop-Location }
}
$stage = Join-Path $root ("source\bin\package-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $stage | Out-Null
foreach ($name in @('IsThereAnyDeal.dll', 'CommonPluginsResources.dll', 'Ardalis.GuardClauses.dll', 'FuzzySharp.dll',
    'SteamKit2.dll', 'protobuf-net.dll', 'extension.yaml', 'icon.png', 'Resources', 'Data', 'Localization')) {
    Copy-Item -LiteralPath (Join-Path $out $name) -Destination $stage -Recurse
}
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination "$stage\LICENSE.txt"
$dist = Join-Path $root 'source\bin\packages'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
& "$Playnite\Toolbox.exe" pack $stage $dist
if ($LASTEXITCODE) { throw 'Packaging failed' }
Get-ChildItem $dist -Filter '*.pext' | Get-FileHash -Algorithm SHA256
