$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot

function Import-TestFunctions([string]$Path, [string[]]$Names) {
    $tokens = $null
    $parseErrors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile($Path, [ref]$tokens, [ref]$parseErrors)
    if ($parseErrors.Count) { throw "Invalid script: $Path" }
    foreach ($name in $Names) {
        $function = $ast.Find({ param($node)
            $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $name
        }, $true)
        if (-not $function) { throw "Missing function: $name" }
        # Define in the caller's scope without executing the build or GUI.
        $function.Extent.Text
    }
}

. (Join-Path $PSScriptRoot 'UsbTouchBridgeRuntime.ps1')
foreach ($definition in (Import-TestFunctions (Join-Path $repository 'build.ps1') @(
    'Get-UsbBridgeBuildFingerprint', 'Copy-LauncherUsbBridgeRuntime',
    'Assert-SafeWorkspaceDirectory', 'Assert-NoReparseChildren', 'Invoke-AppleCapturePidGeneration'))) {
    . ([scriptblock]::Create($definition))
}
foreach ($definition in (Import-TestFunctions (Join-Path $repository 'tools\version-launcher\iPhoneMirrorLauncher.ps1') @(
    'Read-Json', 'Get-BuildScriptSignature', 'Get-LauncherBuildCommand'))) {
    . ([scriptblock]::Create($definition))
}

$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('iphoneMirror-launcher-test-' + [Guid]::NewGuid().ToString('N'))
try {
    $stage = Join-Path $testRoot 'stage'
    $environmentPath = Join-Path $testRoot 'python'
    foreach ($relative in @('stage\src', 'python\Scripts', 'python\Lib\site-packages\sample-1.dist-info', 'driver', 'worktree')) {
        New-Item -ItemType Directory -Path (Join-Path $testRoot $relative) -Force | Out-Null
    }
    $source = Join-Path $stage 'src\bridge.py'
    $metadata = Join-Path $environmentPath 'Lib\site-packages\sample-1.dist-info\METADATA'
    [IO.File]::WriteAllText($source, 'source-v1')
    [IO.File]::WriteAllText((Join-Path $environmentPath 'Scripts\python.exe'), 'python-fixture')
    [IO.File]::WriteAllText((Join-Path $environmentPath 'pyvenv.cfg'), 'python-configuration')
    [IO.File]::WriteAllText($metadata, 'dependency-v1')
    $original = Get-UsbBridgeBuildFingerprint $stage $environmentPath
    if (-not $original -or $original -ne (Get-UsbBridgeBuildFingerprint $stage $environmentPath)) {
        throw 'Identical inputs did not produce a stable cache key.'
    }
    foreach ($relative in @('build\bridge.toc', 'dist\iUsbBridge.exe', 'src\__pycache__\bridge.pyc')) {
        $generated = Join-Path $stage $relative
        New-Item -ItemType Directory -Path (Split-Path -Parent $generated) -Force | Out-Null
        [IO.File]::WriteAllText($generated, 'generated output')
    }
    if ($original -ne (Get-UsbBridgeBuildFingerprint $stage $environmentPath)) {
        throw 'Generated packaging output changed the input cache key.'
    }
    [IO.File]::WriteAllText($source, 'source-v2')
    if ($original -eq (Get-UsbBridgeBuildFingerprint $stage $environmentPath)) { throw 'Changed source did not invalidate the cache.' }
    [IO.File]::WriteAllText($source, 'source-v1')
    [IO.File]::WriteAllText($metadata, 'dependency-v2')
    if ($original -eq (Get-UsbBridgeBuildFingerprint $stage $environmentPath)) { throw 'Changed dependency did not invalidate the cache.' }
    [IO.File]::WriteAllText($metadata, 'dependency-v1')
    [IO.File]::WriteAllText((Join-Path $stage 'new-hook.py'), 'new input')
    if ($original -eq (Get-UsbBridgeBuildFingerprint $stage $environmentPath)) { throw 'Added build input did not invalidate the cache.' }
    if ($null -ne (Get-UsbBridgeBuildFingerprint $stage (Join-Path $testRoot 'missing'))) { throw 'Missing Python environment was accepted.' }

    $Root = $testRoot
    $payload = Join-Path $testRoot 'payload'
    $destination = Join-Path $testRoot 'copied-payload'
    New-Item -ItemType Directory -Path (Join-Path $payload '_internal\nested') -Force | Out-Null
    $entries = foreach ($relative in @('iUsbBridge.exe', '_internal/libusb0.dll',
            '_internal/libusb-1.0.dll', '_internal/nested/module.pyd')) {
        $file = Join-Path $payload $relative
        [IO.File]::WriteAllText($file, "payload fixture: $relative")
        @{ path = $relative; sha256 = (Get-FileHash -LiteralPath $file).Hash }
    }
    @{schema = 1; files = @($entries)} | ConvertTo-Json |
        Set-Content -LiteralPath (Join-Path $payload 'iUsbBridge.runtime.json') -Encoding UTF8
    New-Item -ItemType Directory -Path $destination -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $destination '_internal'), 'incomplete old copy')
    Copy-LauncherUsbBridgeRuntime $payload $destination
    [IO.File]::WriteAllText((Join-Path $destination '_internal\obsolete.dll'), 'old runtime')
    Copy-LauncherUsbBridgeRuntime $payload $destination
    Assert-UsbTouchBridgeRuntime $destination 'Copied runtime fixture'

    $generatedHeader = Join-Path $testRoot 'src\Core\src\Device\AppleUsbDiscovery.h'
    New-Item -ItemType Directory -Path (Split-Path -Parent $generatedHeader) -Force | Out-Null
    [IO.File]::WriteAllText($generatedHeader, 'unchanged')
    $oldTimestamp = [datetime]::UtcNow.AddDays(-1)
    [IO.File]::SetLastWriteTimeUtc($generatedHeader, $oldTimestamp)
    $generator = Join-Path $testRoot 'generate.ps1'
    [IO.File]::WriteAllText($generator, 'param($Root); [IO.File]::WriteAllText((Join-Path $Root "src\Core\src\Device\AppleUsbDiscovery.h"), "unchanged")')
    Invoke-AppleCapturePidGeneration $generator $testRoot $true
    if ([IO.File]::GetLastWriteTimeUtc($generatedHeader) -ne $oldTimestamp) { throw 'An unchanged generated header forced a rebuild.' }
    [IO.File]::WriteAllText($generator, 'param($Root); [IO.File]::WriteAllText((Join-Path $Root "src\Core\src\Device\AppleUsbDiscovery.h"), "changed")')
    Invoke-AppleCapturePidGeneration $generator $testRoot $true
    if ([IO.File]::GetLastWriteTimeUtc($generatedHeader) -eq $oldTimestamp) { throw 'A changed generated header did not trigger a rebuild.' }

    $InstallDir = Join-Path $testRoot 'driver'
    $BuildArguments = '-Configuration Release -SkipTests'
    $worktree = Join-Path $testRoot 'worktree'
    $build = Join-Path $worktree 'build.ps1'
    $legacy = 'param(); Write-Host legacy'
    [IO.File]::WriteAllText($build, $legacy)
    [IO.File]::WriteAllText((Join-Path $InstallDir 'launcher-build.ps1'), 'driver fixture')
    @{ Signatures = @((Get-BuildScriptSignature $legacy)) } | ConvertTo-Json |
        Set-Content -LiteralPath (Join-Path $InstallDir 'build-driver.json') -Encoding UTF8
    $command = Get-LauncherBuildCommand $worktree
    if ($command -notlike '*launcher-build.ps1* -LauncherBuild -SourceRoot*') { throw 'Known baseline did not select the fast driver.' }
    [IO.File]::WriteAllText($build, ($legacy + '; Write-Host changed'))
    if ((Get-LauncherBuildCommand $worktree) -like '*-LauncherBuild*') { throw 'Unknown branch build was overridden.' }
    [IO.File]::WriteAllText($build, 'param([switch]$LauncherBuild, [string]$SourceRoot)')
    $command = Get-LauncherBuildCommand $worktree
    if ($command -notlike '*-LauncherBuild' -or $command -like '*launcher-build.ps1*') { throw 'Native launcher profile was not selected.' }
    Write-Host 'Launcher cache invalidation and compatible build-driver selection tests passed.'
}
finally {
    $resolved = [IO.Path]::GetFullPath($testRoot)
    if ($resolved.StartsWith([IO.Path]::GetTempPath(), [StringComparison]::OrdinalIgnoreCase) -and
        (Split-Path -Leaf $resolved) -match '^iphoneMirror-launcher-test-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
