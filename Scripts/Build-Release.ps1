param(
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version = "1.0.0",

    [string]$InnoCompiler = "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe"
)

$ErrorActionPreference = "Stop"

# Resolve paths relative to the repository.
$Root = Split-Path -Parent $PSScriptRoot

$PublishDirectory = Join-Path $Root "Publish"
$InstallerScript = Join-Path $Root "Installer\InventoryTracker.iss"
$InstallerOutput = Join-Path $PublishDirectory "Installer"

function Invoke-CheckedCommand {
    param(
        [string]$Executable,
        [string[]]$Arguments
    )

    & $Executable @Arguments

    if ($LASTEXITCODE -ne 0) {
        throw "$Executable failed with exit code $LASTEXITCODE."
    }
}

function Write-Step {
    param([string]$Message)

    Write-Host ""
    Write-Host "========================================" -ForegroundColor Cyan
    Write-Host $Message -ForegroundColor Cyan
    Write-Host "========================================" -ForegroundColor Cyan
}

Push-Location $Root

try {
    Write-Step "Building InventoryTracker v$Version"

    # Verify required tools and files.
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw "The .NET SDK was not found."
    }

    if (-not (Test-Path -LiteralPath $InnoCompiler)) {
        throw "Inno Setup compiler not found: $InnoCompiler"
    }

    if (-not (Test-Path -LiteralPath $InstallerScript)) {
        throw "Installer script not found: $InstallerScript"
    }

    # Remove previous generated application packages.
    Write-Step "Cleaning previous publish output"

    foreach ($Folder in @("Api", "Web", "Launcher", "Installer")) {
        $Path = Join-Path $PublishDirectory $Folder

        if (Test-Path -LiteralPath $Path) {
            Remove-Item -LiteralPath $Path -Recurse -Force
        }
    }

    New-Item -ItemType Directory `
        -Path $PublishDirectory -Force | Out-Null

    # Build solution.
    Write-Step "Building solution"

    Invoke-CheckedCommand -Executable "dotnet" -Arguments @(
        "build",
        "-c", "Release",
        "-p:Version=$Version"
    )

    # Run automated tests.
    Write-Step "Running automated tests"

    Invoke-CheckedCommand -Executable "dotnet" -Arguments @(
        "test",
        "-c", "Release",
        "--no-build"
    )

    # Publish application components.
    $Projects = @(
        @{
            Name = "InventoryTracker.Api"
            Output = "Api"
        },
        @{
            Name = "InventoryTracker.Web"
            Output = "Web"
        },
        @{
            Name = "InventoryTracker.Launcher"
            Output = "Launcher"
        }
    )

    foreach ($Project in $Projects) {
        Write-Step "Publishing $($Project.Name)"

        $ProjectPath = Join-Path $Root $Project.Name
        $OutputPath = Join-Path $PublishDirectory $Project.Output

        Invoke-CheckedCommand -Executable "dotnet" -Arguments @(
            "publish",
            $ProjectPath,
            "-c", "Release",
            "-r", "win-x64",
            "--self-contained", "true",
            "-p:Version=$Version",
            "-o", $OutputPath
        )
    }

    # Compile Windows installer.
    Write-Step "Compiling Windows installer"

    Invoke-CheckedCommand -Executable $InnoCompiler -Arguments @(
        "/DMyAppVersion=$Version",
        $InstallerScript
    )

    # Verify installer was generated.
    $InstallerName = "InventoryTracker-v$Version-win-x64-Setup.exe"
    $InstallerPath = Join-Path $InstallerOutput $InstallerName

    if (-not (Test-Path -LiteralPath $InstallerPath)) {
        throw "Expected installer was not generated."
    }

    # Generate SHA-256 checksum.
    Write-Step "Generating SHA-256 checksum"

    $Hash = Get-FileHash `
        -LiteralPath $InstallerPath `
        -Algorithm SHA256

    $ChecksumPath = Join-Path $InstallerOutput "SHA256SUMS.txt"

    "$($Hash.Hash.ToLowerInvariant())  $InstallerName" |
        Set-Content -LiteralPath $ChecksumPath -Encoding ASCII

    # Display successful release information.
    Write-Step "Release build completed successfully"

    Write-Host "Version:   $Version" -ForegroundColor Green
    Write-Host "Installer: $InstallerPath" -ForegroundColor Green
    Write-Host "Checksum:  $ChecksumPath" -ForegroundColor Green

    exit 0
}
catch {
    Write-Host ""
    Write-Host "RELEASE BUILD FAILED" -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Red

    exit 1
}
finally {
    Pop-Location
}
