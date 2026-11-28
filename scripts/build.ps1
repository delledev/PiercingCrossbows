[CmdletBinding()]
param(
    [string]$ValheimPath = $env:VALHEIM_PATH,
    [string]$BepInExPath = $env:BEPINEX_PATH,
    [string]$ConditionalConfigSyncPath = $env:CONDITIONAL_CONFIG_SYNC_PATH,
    [string]$DotnetPath
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $projectRoot 'PiercingCrossbows.csproj'
$gameAssemblies = @('assembly_valheim.dll', 'assembly_utils.dll', 'UnityEngine.dll',
    'UnityEngine.CoreModule.dll', 'UnityEngine.PhysicsModule.dll', 'UnityEngine.AnimationModule.dll')
$coreAssemblies = @('BepInEx.dll', '0Harmony.dll')

function Test-Assemblies([string]$Path, [string[]]$Names) {
    foreach ($name in $Names) {
        if (-not (Test-Path -LiteralPath (Join-Path $Path $name) -PathType Leaf)) { return $false }
    }
    return $true
}

function Find-SteamLibraries {
    $roots = @(
        (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
        (Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam' -ErrorAction SilentlyContinue).InstallPath
        (Get-ItemProperty 'HKLM:\SOFTWARE\Valve\Steam' -ErrorAction SilentlyContinue).InstallPath
    )
    foreach ($base in @($env:ProgramFiles, ${env:ProgramFiles(x86)})) {
        if ($base) { $roots += Join-Path $base 'Steam' }
    }

    foreach ($root in ($roots | Where-Object { $_ } | Select-Object -Unique)) {
        if (-not (Test-Path -LiteralPath $root -PathType Container)) { continue }
        $root
        $libraries = Join-Path $root 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $libraries -PathType Leaf) {
            foreach ($match in [regex]::Matches((Get-Content -LiteralPath $libraries -Raw),
                    '(?m)^\s*"path"\s+"([^"]+)"')) {
                $match.Groups[1].Value.Replace('\\', '\')
            }
        }
    }
}

function Find-SteamInstall([string]$Library, [string]$Id, [string]$Default) {
    $steamApps = Join-Path $Library 'steamapps'
    $manifest = Join-Path $steamApps "appmanifest_$Id.acf"
    $folder = $Default
    if (Test-Path -LiteralPath $manifest -PathType Leaf) {
        $install = [regex]::Match((Get-Content -LiteralPath $manifest -Raw), '"installdir"\s+"([^"]+)"')
        if ($install.Success) { $folder = $install.Groups[1].Value }
    }
    Join-Path (Join-Path $steamApps 'common') $folder
}

function Find-Managed([string]$Root) {
    foreach ($relative in @('valheim_Data\Managed', 'valheim_server_Data\Managed', '.')) {
        $folder = Join-Path $Root $relative
        if (Test-Assemblies $folder $gameAssemblies) { return (Resolve-Path -LiteralPath $folder).Path }
    }
}

function Find-Core([string]$Root) {
    foreach ($relative in @('BepInEx\core', 'core', '.')) {
        $folder = Join-Path $Root $relative
        if (Test-Assemblies $folder $coreAssemblies) { return (Resolve-Path -LiteralPath $folder).Path }
    }
}

$libraries = @(Find-SteamLibraries | Select-Object -Unique)
$clients = @($libraries | ForEach-Object { Find-SteamInstall $_ '892970' 'Valheim' })
$servers = @($libraries | ForEach-Object { Find-SteamInstall $_ '896660' 'Valheim dedicated server' })

if ($ValheimPath) {
    $managed = Find-Managed $ValheimPath
} else {
    foreach ($candidate in @($clients) + @($servers)) {
        $managed = Find-Managed $candidate
        if ($managed) { $ValheimPath = $candidate; break }
    }
}
if (-not $managed) {
    throw "Could not locate Valheim's managed assemblies. Pass -ValheimPath with the installation or Managed directory. Required: $($gameAssemblies -join ', ')."
}

if ($BepInExPath) {
    $core = Find-Core $BepInExPath
} else {
    $core = Find-Core $ValheimPath
    if (-not $core) {
        $candidateRoots = @($clients) + @($servers)
        if ($env:APPDATA) {
            $profileRoot = Join-Path $env:APPDATA 'com.kesomannen.gale\valheim\profiles'
            if (Test-Path -LiteralPath $profileRoot -PathType Container) {
                $candidateRoots += @(Get-ChildItem -LiteralPath $profileRoot -Directory |
                    Select-Object -ExpandProperty FullName)
            }
        }
        $cores = @(foreach ($candidate in $candidateRoots) { Find-Core $candidate })
        $core = $cores | Sort-Object { [Reflection.AssemblyName]::GetAssemblyName((Join-Path $_ 'BepInEx.dll')).Version } -Descending |
            Select-Object -First 1
    }
}
if (-not $core) {
    throw 'Could not locate BepInEx.dll and 0Harmony.dll. Pass -BepInExPath with an installation, mod manager profile, or core directory.'
}
$bepVersion = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $core 'BepInEx.dll')).Version
if ($bepVersion.Major -ne 5) { throw "Expected BepInEx 5, found $bepVersion in $core." }

if (-not $ConditionalConfigSyncPath) {
    $plugins = Join-Path (Split-Path -Parent $core) 'plugins'
    if (Test-Path -LiteralPath $plugins -PathType Container) {
        $ConditionalConfigSyncPath = Get-ChildItem -LiteralPath $plugins -Filter 'ConditionalConfigSync.dll' -File -Recurse |
            Sort-Object { $_.VersionInfo.FileVersionRaw } -Descending |
            Select-Object -First 1 -ExpandProperty FullName
    }
}
if (-not $ConditionalConfigSyncPath -or -not (Test-Path -LiteralPath $ConditionalConfigSyncPath -PathType Leaf)) {
    throw 'Could not locate ConditionalConfigSync.dll. Pass -ConditionalConfigSyncPath with the installed DLL path.'
}
$ConditionalConfigSyncPath = (Resolve-Path -LiteralPath $ConditionalConfigSyncPath).Path
$syncVersion = (Get-Item -LiteralPath $ConditionalConfigSyncPath).VersionInfo.FileVersionRaw
if ($syncVersion -lt [version]'1.0.11') {
    throw "Conditional Config Sync 1.0.11 or newer is required. Found $syncVersion."
}

if (-not $DotnetPath) {
    $localSdk = Join-Path $projectRoot '.local\dotnet\dotnet.exe'
    $DotnetPath = if (Test-Path -LiteralPath $localSdk -PathType Leaf) { $localSdk } else { 'dotnet' }
}
if (-not (Get-Command $DotnetPath -ErrorAction SilentlyContinue)) { throw 'Install the .NET SDK or pass -DotnetPath.' }
$sdk = & $DotnetPath --version
if ($LASTEXITCODE -ne 0 -or "$sdk" -notmatch '^([0-9]+)\.' -or [int]$Matches[1] -lt 8) {
    throw 'An active .NET SDK version 8 or newer is required.'
}

Write-Host "Valheim managed assemblies: $managed"
Write-Host "BepInEx $bepVersion core: $core"
Write-Host "Build SDK: $sdk"
Write-Host "Conditional Config Sync: $ConditionalConfigSyncPath"
$properties = @("-p:ValheimManaged=$managed", "-p:BepInExCore=$core", "-p:ConditionalConfigSyncPath=$ConditionalConfigSyncPath")
& $DotnetPath restore $project @properties
if ($LASTEXITCODE -ne 0) { throw "Restore failed with exit code $LASTEXITCODE." }
& $DotnetPath build $project --configuration Release --no-restore @properties
if ($LASTEXITCODE -ne 0) { throw "Release build failed with exit code $LASTEXITCODE." }

$target = Join-Path $projectRoot 'bin\Release\net48\PiercingCrossbows.dll'
$dist = Join-Path $projectRoot 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
Copy-Item -LiteralPath $target -Destination (Join-Path $dist 'PiercingCrossbows.dll') -Force
Write-Host "Release DLL: $(Join-Path $dist 'PiercingCrossbows.dll')"
