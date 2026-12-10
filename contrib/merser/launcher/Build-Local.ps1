param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'bin'), [string]$FolderUrl = '', [string]$Dependencies = $PSScriptRoot, [string]$CloudManifestUrl = '', [switch]$RequireCloud, [switch]$LocalDropbox)
$LocalDropbox = $true
$ErrorActionPreference = 'Stop'
$compiler = 'C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\Roslyn\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    $locator = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $installation = & $locator -latest -products '*' -property installationPath
    $compiler = Join-Path $installation 'MSBuild\Current\Bin\Roslyn\csc.exe'
}
if (!(Test-Path -LiteralPath $compiler)) { throw 'Install Visual Studio Build Tools with the C# compiler.' }
$refs = Join-Path $Dependencies 'net48\build\.NETFramework\v4.8'
if (!(Test-Path -LiteralPath $refs)) {
    Invoke-WebRequest -UseBasicParsing 'https://api.nuget.org/v3-flatcontainer/microsoft.netframework.referenceassemblies.net48/1.0.3/microsoft.netframework.referenceassemblies.net48.1.0.3.nupkg' -OutFile (Join-Path $PSScriptRoot 'net48.zip')
    Expand-Archive -LiteralPath (Join-Path $PSScriptRoot 'net48.zip') -DestinationPath (Join-Path $PSScriptRoot 'net48')
}
$cecil = Join-Path $Dependencies 'cecil\lib\net40\Mono.Cecil.dll'
if (!(Test-Path -LiteralPath $cecil)) {
    Invoke-WebRequest -UseBasicParsing 'https://api.nuget.org/v3-flatcontainer/mono.cecil/0.11.6/mono.cecil.0.11.6.nupkg' -OutFile (Join-Path $PSScriptRoot 'cecil.zip')
    Expand-Archive -LiteralPath (Join-Path $PSScriptRoot 'cecil.zip') -DestinationPath (Join-Path $PSScriptRoot 'cecil')
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$referenceArguments = @('mscorlib','System','System.Core','System.Drawing','System.Web','System.Web.Extensions','System.Windows.Forms','System.Xml','System.Configuration','System.Net.Http','System.IO.Compression','System.IO.Compression.FileSystem') | ForEach-Object { '/r:' + (Join-Path $refs ($_ + '.dll')) }
function Compile([string[]]$arguments) {
    & $compiler /nologo /noconfig /nostdlib+ /optimize+ @referenceArguments @arguments
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
}
$core = Join-Path $PSScriptRoot 'src\Core.cs'
$remote = Join-Path $PSScriptRoot 'src\Remote.cs'
$client = Join-Path $PSScriptRoot 'src\ClientSourceSync.cs'
$full = Join-Path $PSScriptRoot 'src\FullSync.cs'
$transaction = Join-Path $PSScriptRoot 'src\FileTransaction.cs'
$launcherPatch = Join-Path $PSScriptRoot 'src\LauncherPatch.cs'
$progress = Join-Path $PSScriptRoot 'src\Progress.cs'
$delta = Join-Path $PSScriptRoot 'src\DeltaSync.cs'
$local = Join-Path $PSScriptRoot 'src\LocalFolderSync.cs'
$channels = Join-Path $PSScriptRoot 'src\Channels.cs'
$baseSync = Join-Path $PSScriptRoot 'src\MerserBaseSync.cs'
$dll = Join-Path $OutputDirectory 'ContraDevSync.dll'
Compile @('/target:library', "/out:$dll", "/r:$cecil", $core, $remote, $client, $full, $transaction, $launcherPatch, $progress, $delta, $local, $channels, (Join-Path $PSScriptRoot 'src\OnlinePackage.cs'), $baseSync, (Join-Path $PSScriptRoot 'src\IntegratedUi.cs'))
Compile @('/target:exe', ('/out:' + (Join-Path $OutputDirectory 'ContraDevSync.Tool.exe')), "/r:$dll", (Join-Path $PSScriptRoot 'src\Tool.cs'))
Compile @('/target:exe', ('/out:' + (Join-Path $OutputDirectory 'ClientSource.Tool.exe')), "/r:$dll", (Join-Path $PSScriptRoot 'src\ClientTool.cs'))
Compile @('/target:exe', ('/out:' + (Join-Path $OutputDirectory 'FullSource.Tool.exe')), "/r:$dll", (Join-Path $PSScriptRoot 'src\FullTool.cs'))
Copy-Item -LiteralPath $cecil -Destination (Join-Path $OutputDirectory 'Mono.Cecil.dll') -Force
Compile @('/target:exe', ('/out:' + (Join-Path $OutputDirectory 'Patcher.exe')), "/r:$dll", (Join-Path $PSScriptRoot 'patcher\Patcher.cs'))
$launcher = Join-Path $OutputDirectory 'Contra_Launcher.exe'
if (Test-Path -LiteralPath $launcher) { throw 'Build into a fresh output directory; patched launcher already exists.' }
& (Join-Path $OutputDirectory 'Patcher.exe') (Join-Path $PSScriptRoot 'Contra_Launcher.original.exe') $dll $launcher
if ($LASTEXITCODE -ne 0) { throw 'Patching failed.' }
Compile @('/target:exe', '/platform:x86', ('/out:' + (Join-Path $OutputDirectory 'LauncherJitProbe.exe')), (Join-Path $PSScriptRoot 'tests\LauncherJitProbe.cs'))
& (Join-Path $OutputDirectory 'LauncherJitProbe.exe') $launcher
if ($LASTEXITCODE -ne 0) { throw 'The patched launcher failed CLR startup validation.' }
$config = Join-Path $OutputDirectory 'ContraDevSync.json'
$settings = @{ Enabled = $true; UpdateMode = 'FullFolder'; FolderUrl = $FolderUrl; CloudManifestUrl = $CloudManifestUrl; RequireCloud = [bool]$RequireCloud; FolderPrefix = '!010'; TargetArchive = '!!!ContraX_Dev.big'; MinimumFreeBytes = 1073741824; MaximumSourceBytes = 2147483648 }
if ($LocalDropbox) { $settings.UpdateMode = 'LocalFolder'; $settings.FolderUrl = ''; $settings.CloudManifestUrl = ''; $settings.RequireCloud = $false; $settings.SourcePath = ''; $settings.DropboxRelativePath = 'inserted files\!010'; $settings.RequireDropboxRunning = $true; $settings.QuietMilliseconds = 2000 }
[IO.File]::WriteAllText($config, ($settings | ConvertTo-Json), (New-Object Text.UTF8Encoding($false)))
$helper = Join-Path $OutputDirectory 'ContraDevSync.Apply.exe'
Compile @('/target:winexe', "/out:$helper", $core, $transaction, $progress, (Join-Path $PSScriptRoot 'src\ApplyHelper.cs'))
Compile @('/target:winexe', ('/out:' + (Join-Path $OutputDirectory 'Install.exe')), ('/win32manifest:' + (Join-Path $PSScriptRoot 'src\installer.manifest')), "/r:$cecil", "/resource:$launcher,Contra_Launcher.exe", "/resource:$dll,ContraDevSync.dll", "/resource:$config,ContraDevSync.json", "/resource:$cecil,Mono.Cecil.dll", "/resource:$helper,ContraDevSync.Apply.exe", $core, $remote, $client, $full, $transaction, $launcherPatch, $progress, $delta, $local, $channels, (Join-Path $PSScriptRoot 'src\OnlinePackage.cs'), $baseSync, (Join-Path $PSScriptRoot 'src\Installer.cs'))
Compile @('/target:exe', ('/out:' + (Join-Path $OutputDirectory 'FullTests.exe')), "/r:$dll", "/r:$cecil", (Join-Path $PSScriptRoot 'tests\FullTests.cs'))
Compile @('/target:exe', ('/out:' + (Join-Path $OutputDirectory 'UiTests.exe')), "/r:$dll", (Join-Path $PSScriptRoot 'tests\UiTests.cs'))
Compile @('/target:exe', ('/out:' + (Join-Path $OutputDirectory 'InstallerUiProbe.exe')), (Join-Path $PSScriptRoot 'tests\InstallerUiProbe.cs'))
Compile @('/target:exe', ('/out:' + (Join-Path $OutputDirectory 'LocalFolderTests.exe')), "/r:$dll", ('/r:setup=' + (Join-Path $OutputDirectory 'Install.exe')), (Join-Path $PSScriptRoot 'tests\LocalFolderTests.cs'))
Compile @('/target:exe', ('/out:' + (Join-Path $OutputDirectory 'LocalTool.exe')), "/r:$dll", (Join-Path $PSScriptRoot 'src\LocalTool.cs'))
Compile @('/target:exe', ('/out:' + (Join-Path $OutputDirectory 'LocalLiveProbe.exe')), "/r:$dll", (Join-Path $PSScriptRoot 'tests\LocalLiveProbe.cs'))
Compile @('/target:exe', ('/out:' + (Join-Path $OutputDirectory 'PreviewBuilder.exe')), "/r:$cecil", (Join-Path $PSScriptRoot 'tests\PreviewBuilder.cs'))
Compile @('/target:exe', ('/out:' + (Join-Path $OutputDirectory 'LocalVisualCheck.exe')), "/r:$dll", (Join-Path $PSScriptRoot 'tests\LocalVisualCheck.cs'))
Compile @('/target:exe', ('/out:' + (Join-Path $OutputDirectory 'ChannelTests.exe')), "/r:$dll", ('/r:setup=' + (Join-Path $OutputDirectory 'Install.exe')), (Join-Path $PSScriptRoot 'tests\ChannelTests.cs'))
Compile @('/target:exe', ('/out:' + (Join-Path $OutputDirectory 'ReleaseTool.exe')), "/r:$dll", (Join-Path $PSScriptRoot 'tests\ReleaseTool.cs'))
Compile @('/target:exe', ('/out:' + (Join-Path $OutputDirectory 'ChannelLiveProbe.exe')), "/r:$dll", (Join-Path $PSScriptRoot 'tests\ChannelLiveProbe.cs'))
Write-Output "Built local sync edition: $OutputDirectory"
