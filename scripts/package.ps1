#Requires -Version 7.0
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$source = Join-Path $projectRoot 'hexium'
$dist = Join-Path $projectRoot 'dist'
$dll = Join-Path $dist 'PiercingCrossbows.dll'
$metadataFiles = @('manifest.json', 'README.md', 'CHANGELOG.md', 'icon.png')
foreach ($name in $metadataFiles) {
    $path = Join-Path $source $name
    if (-not (Test-Path -LiteralPath $path -PathType Leaf) -or (Get-Item -LiteralPath $path).Length -eq 0) {
        throw "Missing or empty package file: $path"
    }
}
if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) { throw 'Run build.ps1 before packaging.' }

$manifestFile = Join-Path $source 'manifest.json'
$manifest = Get-Content -LiteralPath $manifestFile -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable
$fields = @('name', 'version_number', 'website_url', 'description', 'dependencies')
foreach ($field in $fields) {
    if (-not $manifest.Contains($field)) { throw "Manifest is missing $field." }
}
$coreVersionPattern = '(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)'
$versionPattern = "$coreVersionPattern(?:-(?:alpha|beta|rc)\.[0-9]+)?"
if ($manifest.name -cne 'PiercingCrossbows' -or
    $manifest.version_number -isnot [string] -or $manifest.version_number -cnotmatch "\A$versionPattern\z" -or
    $manifest.description -isnot [string] -or [string]::IsNullOrWhiteSpace($manifest.description) -or $manifest.description.Length -gt 256 -or
    $manifest.website_url -isnot [string] -or
    ($manifest.website_url -ne '' -and $manifest.website_url -notmatch '^https?://[^\s]+$')) {
    throw 'Manifest name, version, description or website URL is invalid.'
}
if ($manifest.dependencies -isnot [array]) {
    throw 'Manifest dependencies must be an array.'
}
foreach ($dependency in $manifest.dependencies) {
    if ($dependency -isnot [string] -or
        $dependency -cnotmatch "\A[^\s]+-[A-Za-z0-9_]{1,128}-$versionPattern\z") {
        throw "Dependency must follow TeamName-ModName-Version: $dependency"
    }
}

# Read the BepInPlugin attribute directly from ECMA-335 metadata. Packaging needs only the built DLL.
Add-Type -AssemblyName System.Reflection.Metadata
$stream = [IO.File]::OpenRead($dll)
try {
    $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
    try {
        $reader = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        $identity = $reader.GetAssemblyDefinition()
        $version = $manifest.version_number
        $assemblyVersion = ($version -split '-', 2)[0] + '.0'
        if ($reader.GetString($identity.Name) -cne $manifest.name -or $identity.Version.ToString() -cne $assemblyVersion) {
            throw 'DLL assembly identity does not match manifest.json.'
        }

        $pluginCount = 0
        foreach ($typeHandle in $reader.TypeDefinitions) {
            $type = $reader.GetTypeDefinition($typeHandle)
            foreach ($attributeHandle in $type.GetCustomAttributes()) {
                $attribute = $reader.GetCustomAttribute($attributeHandle)
                if ($attribute.Constructor.Kind -ne 'MemberReference') { continue }
                $member = $reader.GetMemberReference([System.Reflection.Metadata.MemberReferenceHandle]$attribute.Constructor)
                if ($member.Parent.Kind -ne 'TypeReference') { continue }
                $reference = $reader.GetTypeReference([System.Reflection.Metadata.TypeReferenceHandle]$member.Parent)
                if ($reader.GetString($reference.Name) -cne 'BepInPlugin' -or
                    $reader.GetString($reference.Namespace) -cne 'BepInEx') { continue }

                $blob = $reader.GetBlobReader($attribute.Value)
                if ($blob.ReadUInt16() -ne 1 -or
                    $blob.ReadSerializedString() -cne 'com.delle.piercingcrossbows' -or
                    $blob.ReadSerializedString() -cne $manifest.name -or
                    $blob.ReadSerializedString() -cne $version) {
                    throw 'BepInPlugin GUID, name or version does not match the package.'
                }
                $pluginCount++
            }
        }
        if ($pluginCount -ne 1) { throw 'Expected exactly one BepInPlugin attribute in the DLL.' }
    } finally { $pe.Dispose() }
} finally { $stream.Dispose() }

Add-Type -AssemblyName System.Drawing
$iconFile = [IO.File]::OpenRead((Join-Path $source 'icon.png'))
try {
    $icon = [Drawing.Image]::FromStream($iconFile, $false, $true)
    if ($icon.RawFormat.Guid -ne [Drawing.Imaging.ImageFormat]::Png.Guid -or $icon.Width -ne 256 -or $icon.Height -ne 256) {
        throw 'icon.png must be a valid 256 x 256 PNG.'
    }
} finally {
    if ($icon) { $icon.Dispose() }
    $iconFile.Dispose()
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = Join-Path $dist "$($manifest.name)-$version.zip"
$staging = Join-Path $dist ('.package-' + [Guid]::NewGuid().ToString('N'))
$stagedZip = Join-Path $staging 'package.zip'
$stagedFiles = Join-Path $staging 'files'
$plugins = Join-Path $stagedFiles 'plugins'
$expected = @($metadataFiles) + @('plugins/PiercingCrossbows.dll')
$stagedPaths = @()
try {
    New-Item -ItemType Directory -Path $plugins -Force | Out-Null
    foreach ($name in $metadataFiles) {
        $stagedPath = Join-Path $stagedFiles $name
        Copy-Item -LiteralPath (Join-Path $source $name) -Destination $stagedPath
        $stagedPaths += $stagedPath
    }
    $stagedDll = Join-Path $plugins 'PiercingCrossbows.dll'
    Copy-Item -LiteralPath $dll -Destination $stagedDll
    $stagedPaths += $stagedDll
    [IO.Compression.ZipFile]::CreateFromDirectory($stagedFiles, $stagedZip, [IO.Compression.CompressionLevel]::Optimal, $false)

    if ((Get-Item -LiteralPath $stagedZip).Length -gt 512MB) {
        throw 'The ZIP exceeds the Hexium size limit of 512 MB.'
    }

    $archive = [IO.Compression.ZipFile]::OpenRead($stagedZip)
    try {
        $names = @($archive.Entries | ForEach-Object { $_.FullName })
        if ($names.Count -ne $expected.Count -or (Compare-Object $expected $names -CaseSensitive)) {
            throw 'ZIP entries do not match the release layout.'
        }
        for ($index = 0; $index -lt $expected.Count; $index++) {
            $entry = $archive.GetEntry($expected[$index])
            $contents = $entry.Open()
            try {
                $expectedHash = (Get-FileHash -LiteralPath $stagedPaths[$index] -Algorithm SHA256).Hash
                if ((Get-FileHash -InputStream $contents -Algorithm SHA256).Hash -ne $expectedHash) {
                    throw "ZIP entry does not match the staged file: $($entry.FullName)"
                }
            } finally { $contents.Dispose() }
        }
    } finally { $archive.Dispose() }

    Move-Item -LiteralPath $stagedZip -Destination $zip -Force
    Write-Host "Validated Hexium ZIP: $zip"
} finally {
    # Clean up only the paths created by this invocation.
    foreach ($file in @($stagedPaths) + @($stagedZip)) {
        if (Test-Path -LiteralPath $file -PathType Leaf) { Remove-Item -LiteralPath $file }
    }
    foreach ($folder in @($plugins, $stagedFiles, $staging)) {
        if ((Test-Path -LiteralPath $folder -PathType Container) -and
            -not (Get-ChildItem -LiteralPath $folder -Force | Select-Object -First 1)) {
            Remove-Item -LiteralPath $folder
        }
    }
}
