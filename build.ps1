# SimiOS Build Script for Windows
# This script automates the build process for SimiOS

param(
    [Parameter(Mandatory=$false)]
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    
    [Parameter(Mandatory=$false)]
    [switch]$Clean,
    
    [Parameter(Mandatory=$false)]
    [switch]$CleanAll,
    
    [Parameter(Mandatory=$false)]
    [switch]$SkipSubmodules,
    
    [Parameter(Mandatory=$false)]
    [switch]$SkipRestore,
    
    [Parameter(Mandatory=$false)]
    [switch]$Publish,
    
    [Parameter(Mandatory=$false)]
    [switch]$Run
)

Write-Host "=== SimiOS Build Script ===" -ForegroundColor Cyan
Write-Host "Configuration: $Configuration" -ForegroundColor Yellow
Write-Host ""

function Test-Command($cmdname) {
    return [bool](Get-Command -Name $cmdname -ErrorAction SilentlyContinue)
}

Write-Host "Checking prerequisites..." -ForegroundColor Cyan
if (-not (Test-Command "git")) {
    Write-Host "ERROR: Git is not installed or not in PATH" -ForegroundColor Red
    exit 1
}

if (-not (Test-Command "dotnet")) {
    Write-Host "ERROR: .NET SDK is not installed or not in PATH" -ForegroundColor Red
    exit 1
}

$dotnetVersion = dotnet --version
Write-Host "Found .NET SDK version: $dotnetVersion" -ForegroundColor Green

if ($CleanAll) {
    Write-Host ""
    Write-Host "Deep cleaning all build artifacts (including FreeSO submodule)..." -ForegroundColor Cyan
    
    $binFolders = Get-ChildItem -Path . -Include bin -Recurse -Directory -ErrorAction SilentlyContinue
    $objFolders = Get-ChildItem -Path . -Include obj -Recurse -Directory -ErrorAction SilentlyContinue
    
    $totalFolders = $binFolders.Count + $objFolders.Count
    Write-Host "  Found $totalFolders folders to remove" -ForegroundColor Gray
    
    foreach ($folder in $binFolders) {
        Remove-Item -Path $folder.FullName -Recurse -Force -ErrorAction SilentlyContinue
        Write-Host "  Removed $($folder.FullName -replace [regex]::Escape($PWD.Path + '\'), '')" -ForegroundColor DarkGray
    }
    
    foreach ($folder in $objFolders) {
        Remove-Item -Path $folder.FullName -Recurse -Force -ErrorAction SilentlyContinue
        Write-Host "  Removed $($folder.FullName -replace [regex]::Escape($PWD.Path + '\'), '')" -ForegroundColor DarkGray
    }
    
    Write-Host "Deep clean complete!" -ForegroundColor Green
}
elseif ($Clean) {
    Write-Host ""
    Write-Host "Cleaning SimiOS build artifacts..." -ForegroundColor Cyan
    
    if (Test-Path "Client\SimiOS\SimiOS.Windows\bin") {
        Remove-Item -Path "Client\SimiOS\SimiOS.Windows\bin" -Recurse -Force
        Write-Host "  Removed SimiOS.Windows\bin" -ForegroundColor Gray
    }
    
    if (Test-Path "Client\SimiOS\SimiOS.Windows\obj") {
        Remove-Item -Path "Client\SimiOS\SimiOS.Windows\obj" -Recurse -Force
        Write-Host "  Removed SimiOS.Windows\obj" -ForegroundColor Gray
    }
    
    if (Test-Path "Client\SimiOS\SimiOS.Client\bin") {
        Remove-Item -Path "Client\SimiOS\SimiOS.Client\bin" -Recurse -Force
        Write-Host "  Removed SimiOS.Client\bin" -ForegroundColor Gray
    }
    
    if (Test-Path "Client\SimiOS\SimiOS.Client\obj") {
        Remove-Item -Path "Client\SimiOS\SimiOS.Client\obj" -Recurse -Force
        Write-Host "  Removed SimiOS.Client\obj" -ForegroundColor Gray
    }
    
    Write-Host "Clean complete!" -ForegroundColor Green
}

if (-not $SkipSubmodules) {
    Write-Host ""
    Write-Host "Initializing submodules..." -ForegroundColor Cyan
    git submodule update --init --recursive
    if ($LASTEXITCODE -ne 0) {
        Write-Host "ERROR: Failed to initialize submodules" -ForegroundColor Red
        exit 1
    }
    Write-Host "Submodules initialized!" -ForegroundColor Green
}

Write-Host ""
Write-Host "Running Protobuild (optional)..." -ForegroundColor Cyan
if (Test-Path "FreeSO\Other\libs\FSOMonoGame\Protobuild.exe") {
    Push-Location "FreeSO\Other\libs\FSOMonoGame"
    .\Protobuild.exe --generate 2>$null
    if ($LASTEXITCODE -eq 0) {
        Write-Host "  Protobuild completed successfully" -ForegroundColor Green
    } else {
        Write-Host "  Protobuild failed (this is OK, continuing...)" -ForegroundColor Yellow
    }
    Pop-Location
} else {
    Write-Host "  Protobuild not found (this is OK, continuing...)" -ForegroundColor Yellow
}

if (-not $SkipRestore) {
    Write-Host ""
    Write-Host "Restoring dependencies..." -ForegroundColor Cyan
    
    Write-Host "  Restoring SimiOS..." -ForegroundColor Gray
    dotnet restore Client\SimiOS\SimiOS.sln
    if ($LASTEXITCODE -ne 0) {
        Write-Host "ERROR: Failed to restore SimiOS dependencies" -ForegroundColor Red
        exit 1
    }
    
    Write-Host "  Restoring FreeSO..." -ForegroundColor Gray
    dotnet restore FreeSO\TSOClient\FreeSO.sln
    if ($LASTEXITCODE -ne 0) {
        Write-Host "WARNING: Failed to restore FreeSO dependencies (continuing...)" -ForegroundColor Yellow
    }
    
    Write-Host "  Restoring Roslyn JIT..." -ForegroundColor Gray
    Push-Location "FreeSO\TSOClient\FSO.SimAntics.JIT.Roslyn"
    dotnet restore 2>$null
    if ($LASTEXITCODE -ne 0) {
        Write-Host "  Roslyn restore failed (optional, continuing...)" -ForegroundColor Yellow
    }
    Pop-Location
    
    Write-Host "Dependencies restored!" -ForegroundColor Green
}

Write-Host ""
Write-Host "Building SimiOS ($Configuration)..." -ForegroundColor Cyan
dotnet build Client\SimiOS\SimiOS.sln -c $Configuration --no-restore
if ($LASTEXITCODE -ne 0) {
    Write-Host "ERROR: Build failed" -ForegroundColor Red
    exit 1
}

# Publish mode: create user-friendly directory structure
if ($Publish) {
    Write-Host ""
    Write-Host "=== Publishing SimiOS ===" -ForegroundColor Cyan
    
    # Check for Native AOT prerequisites (Visual Studio C++ build tools)
    Write-Host "Checking for Native AOT prerequisites..." -ForegroundColor Gray
    $vsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    $hasVcTools = $false
    
    if (Test-Path $vsWhere) {
        # Use -all -products * to find Build Tools as well as full Visual Studio
        $vcToolsPath = & $vsWhere -all -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath 2>$null | Select-Object -First 1
        if ($vcToolsPath) {
            $hasVcTools = $true
            Write-Host "  Found Visual Studio C++ tools at: $vcToolsPath" -ForegroundColor Green
        }
    }
    
    if (-not $hasVcTools) {
        Write-Host ""
        Write-Host "ERROR: Native AOT requires Visual Studio C++ build tools." -ForegroundColor Red
        Write-Host ""
        Write-Host "Install with:" -ForegroundColor Yellow
        Write-Host "  winget install Microsoft.VisualStudio.2022.BuildTools --override `"--add Microsoft.VisualStudio.Workload.VCTools --includeRecommended`"" -ForegroundColor Cyan
        Write-Host ""
        Write-Host "Or install Visual Studio 2022 with the 'Desktop development with C++' workload." -ForegroundColor Yellow
        exit 1
    }
    
    $buildOutput = "publish\game-win"
    $finalDir = "publish\SimiOS-Windows"

    # The game, self-contained: the .NET runtime comes with it, players install nothing else
    Write-Host ""
    Write-Host "Step 0: Publishing the game (self-contained, win-x64)..." -ForegroundColor Gray
    if (Test-Path $buildOutput) { Remove-Item -Path $buildOutput -Recurse -Force }
    dotnet publish Client\SimiOS\SimiOS.Windows\SimiOS.Windows.csproj -c $Configuration -r win-x64 --self-contained true -o $buildOutput
    if ($LASTEXITCODE -ne 0) {
        Write-Host "ERROR: Failed to publish the game" -ForegroundColor Red
        exit 1
    }
    
    # Clean previous publish
    if (Test-Path $finalDir) {
        Remove-Item -Path $finalDir -Recurse -Force
    }
    
    # Step 1: Build the launcher stub with Native AOT
    Write-Host ""
    Write-Host "Step 1: Building launcher stub (Native AOT)..." -ForegroundColor Gray
    dotnet publish Client\SimiOS\SimiOS.Launcher\SimiOS.Launcher.csproj `
        -c $Configuration `
        -r win-x64 `
        -o "publish\launcher-win"
    
    if ($LASTEXITCODE -ne 0) {
        Write-Host "ERROR: Failed to build launcher stub" -ForegroundColor Red
        exit 1
    }
    
    # Step 2: Create final directory structure using build output (not publish)
    Write-Host ""
    Write-Host "Step 2: Creating final directory structure..." -ForegroundColor Gray
    
    New-Item -ItemType Directory -Path $finalDir -Force | Out-Null
    New-Item -ItemType Directory -Path "$finalDir\lib" -Force | Out-Null
    
    # Copy launcher to root
    Copy-Item -Path "publish\launcher-win\SimiOS.exe" -Destination "$finalDir\SimiOS.exe"
    
    # Copy all build output files to lib/
    Write-Host "  Copying build output to lib/..." -ForegroundColor Gray
    Copy-Item -Path "$buildOutput\*" -Destination "$finalDir\lib\" -Recurse -Force

    # Remove unused TSO/server content (not needed in TS1/SimiOS mode)
    Write-Host "  Removing unused TSO content files..." -ForegroundColor Gray
    $unusedDirs = @(
        # TSO object/patch data — SimiOS uses TS1 game FAR files instead
        "$finalDir\lib\Content\Objects",
        "$finalDir\lib\Content\Patch",
        # TSO avatar IFFs — TS1 avatar data comes from game FAR files
        "$finalDir\lib\Content\Avatar",
        # FreeSO mesh overrides for TSO objects
        "$finalDir\lib\Content\MeshReplace",
        # OpenGL ES2 shaders — desktop always uses GLVer 3+
        "$finalDir\lib\Content\iOS",
        # TSO online city data
        "$finalDir\lib\Content\Cities",
        # FreeSO lot blueprint
        "$finalDir\lib\Content\Blueprints",
        # Server-only
        "$finalDir\lib\DatabaseScripts",
        "$finalDir\lib\MailTemplates",
        # SimAntics visual debugger resources
        "$finalDir\lib\IDERes"
    )
    foreach ($dir in $unusedDirs) {
        if (Test-Path $dir) { Remove-Item -Recurse -Force $dir }
    }
    # .NET locale satellite assemblies (Roslyn/IDE strings — not game content)
    $localeDirs = @("ru","ja","fr","de","it","pl","ko","es","pt-BR","tr","cs","zh-Hans","zh-Hant","sv","ro","hu")
    foreach ($locale in $localeDirs) {
        $localeDir = "$finalDir\lib\$locale"
        if (Test-Path $localeDir) { Remove-Item -Recurse -Force $localeDir }
    }
    # Keep only win/ and win-x64/ native runtimes — drop android, iOS, linux, osx, etc.
    $runtimesDir = "$finalDir\lib\runtimes"
    if (Test-Path $runtimesDir) {
        Get-ChildItem $runtimesDir -Directory |
            Where-Object { $_.Name -notin @("win", "win-x64") } |
            ForEach-Object { Remove-Item $_.FullName -Recurse -Force }
    }

    # Clean up temporary directories
    Remove-Item -Path "publish\launcher-win" -Recurse -Force -ErrorAction SilentlyContinue
    
    Write-Host ""
    Write-Host "=== Publish Complete! ===" -ForegroundColor Green
    Write-Host ""
    Write-Host "Output directory: $((Resolve-Path $finalDir).Path)" -ForegroundColor Cyan
    Write-Host ""
    Write-Host "Directory structure:" -ForegroundColor Gray
    Write-Host "  SimiOS-Windows/" -ForegroundColor White
    Write-Host "    SimiOS.exe      <- Run this!" -ForegroundColor Green
    Write-Host "    lib/              <- Game files (don't modify)" -ForegroundColor DarkGray
    Write-Host ""
    Write-Host "The .NET runtime is included (self-contained): nothing else to install." -ForegroundColor Gray

    # The installer, SimiOS-Setup.exe, when Inno Setup 6 is installed (https://jrsoftware.org/isdl.php)
    $iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    if (Test-Path $iscc) {
        Write-Host ""
        Write-Host "Building the installer..." -ForegroundColor Gray
        $version = ([regex]::Match((Get-Content "Client\SimiOS\SimiOS.Client\SimiOSVersion.cs" -Raw), 'Current = "([^"]+)"')).Groups[1].Value
        & $iscc "/DSourceDir=$((Resolve-Path $finalDir).Path)" "/DAppVersion=$version" "Client\SimiOS\SimiOS.Windows\Installer\SimiOS.iss"
        if ($LASTEXITCODE -eq 0) {
            Write-Host "Installer: Client\SimiOS\SimiOS.Windows\Installer\Output\SimiOS-Setup-$version.exe" -ForegroundColor Cyan
        }
    } else {
        Write-Host "Inno Setup 6 not found: no installer made (install it to get SimiOS-Setup.exe)." -ForegroundColor Yellow
    }
    exit 0
}

Write-Host ""
Write-Host "=== Build Complete! ===" -ForegroundColor Green
$exePath = "Client\SimiOS\SimiOS.Windows\bin\$Configuration\net9.0-windows\SimiOS.exe"
Write-Host "Executable: $exePath" -ForegroundColor Cyan
Write-Host ""
Write-Host "TIP: Use -Publish to create a distributable package with clean directory structure." -ForegroundColor Yellow

if ($Run) {
    Write-Host ""
    Write-Host "Launching SimiOS..." -ForegroundColor Cyan
    & $exePath
}
