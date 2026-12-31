param(
    [switch]$SelfTest,
    [string]$SampleImage
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'WXQHelper.csproj'
$stage = Join-Path $PSScriptRoot 'obj\单文件'
dotnet publish $project --configuration Release --runtime win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o $stage
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if ($SelfTest) {
    $dll = Join-Path $PSScriptRoot 'bin\Release\net10.0-windows10.0.19041.0\win-x64\WXQHelper.dll'
    $log = Join-Path $PSScriptRoot 'obj\self-test.txt'
    $arguments = @($dll, '--self-test', $log)
    if ($SampleImage) { $arguments += $SampleImage }
    dotnet @arguments
    $testExit = $LASTEXITCODE
    if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Encoding UTF8 }
    if ($testExit -ne 0) { exit $testExit }
}

$destination = Join-Path (Split-Path -Parent $PSScriptRoot) '万象棋按键助手.exe'
Copy-Item -LiteralPath (Join-Path $stage 'WXQHelper.exe') -Destination $destination
Get-Item -LiteralPath $destination
