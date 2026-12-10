param(
    [ValidateSet('Diagnostics', 'Tester')]
    [string]$Target = 'Diagnostics'
)

$ErrorActionPreference = 'Stop'

function Write-OriginalIcon([string]$archivePath, [string]$iconPath) {
    $expectedLength = 1001624
    $expectedHash = 'AF4308D1BCDE5AB27EB2AB5EA571E34062DA05360D07B78C60A8CFC9D28756BF'
    $archive = [IO.Compression.ZipFile]::OpenRead($archivePath)
    try {
        $entry = $archive.GetEntry('Hello Kitty.exe')
        if ($null -eq $entry -or $entry.Length -ne $expectedLength) {
            throw 'The private archive does not contain the expected Hello Kitty.exe icon source.'
        }

        $reader = [IO.BinaryReader]::new($entry.Open())
        try {
            $bytes = $reader.ReadBytes($expectedLength)
            if ($bytes.Length -ne $expectedLength -or $reader.BaseStream.ReadByte() -ne -1) {
                throw 'The Hello Kitty.exe icon source does not match its expected length.'
            }
        }
        finally {
            $reader.Dispose()
        }
    }
    finally {
        $archive.Dispose()
    }

    $sha256 = [Security.Cryptography.SHA256]::Create()
    try {
        $hash = [BitConverter]::ToString($sha256.ComputeHash($bytes)).Replace('-', '')
        if ($hash -ne $expectedHash) {
            throw 'The Hello Kitty.exe icon source does not match its expected SHA-256.'
        }
    }
    finally {
        $sha256.Dispose()
    }

    # The verified executable provides the group header and two image records.
    # An ICO stores a file offset in each record in place of the PE resource ID.
    $groupOffset = 0xE852C
    $writer = [IO.BinaryWriter]::new([IO.File]::Open($iconPath, [IO.FileMode]::CreateNew))
    try {
        $writer.Write($bytes, $groupOffset, 6)
        $writer.Write($bytes, $groupOffset + 6, 12)
        $writer.Write([uint32]38)
        $writer.Write($bytes, $groupOffset + 20, 12)
        $writer.Write([uint32]2254)
        $writer.Write($bytes, 0xE1CF0, 2216)
        $writer.Write($bytes, 0xE2598, 3752)
    }
    finally {
        $writer.Dispose()
    }
}

$tempRoot = Get-Item -LiteralPath 'D:\BuildWork\Temp'
if (-not $tempRoot.PSIsContainer -or ($tempRoot.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'D:\BuildWork\Temp must be a physical directory.'
}

$buildPath = Join-Path $tempRoot.FullName ('hello-kitty-izmo-' + [Guid]::NewGuid().ToString('N'))
$offlineFeed = Join-Path $buildPath 'offline-feed'
New-Item -ItemType Directory -Path $offlineFeed | Out-Null

$buildEnvironment = @{
    TEMP = $buildPath
    TMP = $buildPath
    DOTNET_CLI_HOME = Join-Path $buildPath 'dotnet-home'
    DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    DOTNET_NOLOGO = '1'
    DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
    DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
    MSBUILDDISABLENODEREUSE = '1'
    NUGET_PACKAGES = Join-Path $buildPath 'packages'
    NUGET_HTTP_CACHE_PATH = Join-Path $buildPath 'nuget-http'
    NUGET_PLUGINS_CACHE_PATH = Join-Path $buildPath 'nuget-plugins'
}
$previous = @{}

try {
    foreach ($name in $buildEnvironment.Keys) {
        $previous[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
        [Environment]::SetEnvironmentVariable($name, $buildEnvironment[$name], 'Process')
    }

    $projectFile = if ($Target -eq 'Tester') { 'Bench\IzmoLightTester.csproj' } else { 'IzmoDiagnostics.csproj' }
    $project = Join-Path $PSScriptRoot $projectFile
    $artifacts = Join-Path $buildPath 'artifacts'
    $publish = Join-Path $buildPath 'publish'
    $iconPublishArguments = @()
    $originalArchive = Join-Path $PSScriptRoot 'PrivateInputs\Rivera-Hello-Kitty.zip'
    if ($Target -eq 'Tester' -and (Test-Path -LiteralPath $originalArchive -PathType Leaf)) {
        $iconPath = Join-Path $buildPath 'HelloKitty.ico'
        Write-OriginalIcon $originalArchive $iconPath
        $iconPublishArguments += "-p:ApplicationIcon=$iconPath"
    }

    dotnet publish $project --configuration Release --runtime win-x64 --no-self-contained `
        --artifacts-path $artifacts --output $publish --disable-build-servers `
        -p:PublishSingleFile=true -p:EnableSingleFileAnalyzer=false -p:NuGetAudit=false `
        "-p:RestoreSources=$offlineFeed" @iconPublishArguments | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "Build failed in $buildPath (exit code $LASTEXITCODE)."
    }

    Join-Path $publish ([IO.Path]::GetFileNameWithoutExtension($projectFile) + '.exe')
}
finally {
    foreach ($name in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($name, $previous[$name], 'Process')
    }
}
