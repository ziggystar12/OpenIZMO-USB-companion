param(
    [ValidateSet('Diagnostics', 'Tester')]
    [string]$Target = 'Diagnostics'
)

$ErrorActionPreference = 'Stop'

$tempRoot = Get-Item -LiteralPath 'D:\BuildWork\Temp'
if (-not $tempRoot.PSIsContainer -or ($tempRoot.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'D:\BuildWork\Temp must be a physical directory.'
}

$buildPath = Join-Path $tempRoot.FullName ('openizmo-' + [Guid]::NewGuid().ToString('N'))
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
    $executableName = if ($Target -eq 'Tester') { 'OpenIZMO.exe' } else { 'IzmoDiagnostics.exe' }
    $project = Join-Path $PSScriptRoot $projectFile
    $artifacts = Join-Path $buildPath 'artifacts'
    $publish = Join-Path $buildPath 'publish'

    dotnet publish $project --configuration Release --runtime win-x64 --no-self-contained `
        --artifacts-path $artifacts --output $publish --disable-build-servers `
        -p:PublishSingleFile=true -p:EnableSingleFileAnalyzer=false -p:NuGetAudit=false `
        "-p:RestoreSources=$offlineFeed" | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "Build failed in $buildPath (exit code $LASTEXITCODE)."
    }

    Join-Path $publish $executableName
}
finally {
    foreach ($name in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($name, $previous[$name], 'Process')
    }
}
