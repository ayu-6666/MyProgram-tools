param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $PSScriptRoot
$Publish = Join-Path $Root "publish"
$ReadmePath = Join-Path $Root "README.md"
$HtmlHelpInstaller = if ($env:HTMLHELP_EXE) {
    $env:HTMLHELP_EXE
}
else {
    @(
        (Join-Path $Root "ChmGenerator\htmlhelp.exe"),
        (Join-Path $PSScriptRoot "htmlhelp.exe"),
        "C:\Users\ASUS\Downloads\htmlhelp.exe"
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
}

trap {
    Write-Host ""
    Write-Host "[ERROR] Packaging failed: $($_.Exception.Message)" -ForegroundColor Red
    $position = $_.InvocationInfo.PositionMessage
    if ($position) {
        Write-Host ("        " + $position.Trim()) -ForegroundColor DarkGray
    }
    exit 1
}

function Remove-PathWithRetry {
    param(
        [string]$Path,
        [int]$Attempts = 5
    )

    if (-not (Test-Path -LiteralPath $Path)) {
        return
    }

    for ($i = 1; $i -le $Attempts; $i++) {
        try {
            Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction Stop
            return
        }
        catch {
            if ($i -eq $Attempts) {
                throw "Cannot delete '$Path'. Close any program using this folder and try again. $($_.Exception.Message)"
            }
            Start-Sleep -Milliseconds 600
        }
    }
}

function Stop-ProcessesUsingPublish {
    $publishPrefix = [System.IO.Path]::GetFullPath($Publish).TrimEnd('\') + '\'

    foreach ($name in @("ChmGenerator", "HtmlBase64Embedder", "FavIconMaker", "ChibiAnimeStudio")) {
        Get-Process -Name $name -ErrorAction SilentlyContinue | ForEach-Object {
            try {
                $exePath = $_.Path
                if ($exePath -and
                    [System.IO.Path]::GetFullPath($exePath).StartsWith($publishPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
                    Write-Host "[WARN] Closing packaged process that locks publish: $name (PID $($_.Id))" -ForegroundColor Yellow
                    Stop-Process -Id $_.Id -Force -ErrorAction Stop
                    Start-Sleep -Milliseconds 300
                }
            }
            catch {
                # 无法读取路径或结束进程时，交给后续删除重试处理
            }
        }
    }
}

function Get-ProjectVersion {
    param(
        [string]$AssemblyInfoPath,
        [string]$ProjectPath
    )

    $version = $null

    if ($AssemblyInfoPath -and (Test-Path -LiteralPath $AssemblyInfoPath)) {
        $text = [System.IO.File]::ReadAllText($AssemblyInfoPath)
        $match = [regex]::Match($text, 'AssemblyVersion\("([^"]+)"\)')
        if ($match.Success) {
            $version = $match.Groups[1].Value
        }
    }

    if (-not $version -and $ProjectPath -and (Test-Path -LiteralPath $ProjectPath)) {
        $text = [System.IO.File]::ReadAllText($ProjectPath)
        $match = [regex]::Match($text, '<Version>([^<]+)</Version>')
        if ($match.Success) {
            $version = $match.Groups[1].Value.Trim()
        }
        else {
            # SDK 风格工程未写 <Version> 时，默认程序集版本为 1.0.0
            $version = "1.0.0"
        }
    }

    if (-not $version) {
        throw "Cannot read project version from '$AssemblyInfoPath' or '$ProjectPath'."
    }

    $parts = $version.Split(".")
    if ($parts.Length -eq 4 -and $parts[3] -eq "0") {
        $version = ($parts[0..2] -join ".")
    }
    return $version
}

function Find-InnoCompiler {
    $candidates = @(
        (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"),
        (Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe")
    )

    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate)) {
            return $candidate
        }
    }

    $registryPaths = @(
        "HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1",
        "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1"
    )
    foreach ($registryPath in $registryPaths) {
        try {
            $entry = Get-ItemProperty -LiteralPath $registryPath -ErrorAction Stop
            $compiler = Join-Path $entry.InstallLocation "ISCC.exe"
            if (Test-Path -LiteralPath $compiler) {
                return $compiler
            }
        }
        catch {
            # 继续查找下一处
        }
    }

    return $null
}

function Copy-BuildOutput {
    param([string]$SourceDir, [string]$StageDir)

    if (-not (Test-Path -LiteralPath $SourceDir)) {
        throw "Build output not found: $SourceDir"
    }

    if (Test-Path -LiteralPath $StageDir) {
        Remove-PathWithRetry -Path $StageDir
    }
    New-Item -ItemType Directory -Path $StageDir -Force | Out-Null
    Copy-Item -Path (Join-Path $SourceDir "*") -Destination $StageDir -Recurse -Force

    Get-ChildItem -LiteralPath $StageDir -Recurse -File |
        Where-Object { $_.Extension -eq ".pdb" -or $_.Extension -eq ".xml" } |
        Remove-Item -Force
}

$InnoCompiler = Find-InnoCompiler
if (-not $InnoCompiler) {
    throw "Inno Setup 6 compiler (ISCC.exe) was not found. Install Inno Setup 6 or add its folder to PATH."
}
if (-not $HtmlHelpInstaller -or -not (Test-Path -LiteralPath $HtmlHelpInstaller)) {
    throw "htmlhelp.exe was not found. Put it at ChmGenerator\htmlhelp.exe, set the HTMLHELP_EXE environment variable, or place it at C:\Users\ASUS\Downloads\htmlhelp.exe."
}
Write-Host "[INFO] Inno Setup compiler: $InnoCompiler" -ForegroundColor Cyan
Write-Host "[INFO] htmlhelp.exe: $HtmlHelpInstaller" -ForegroundColor Cyan

Write-Host "[INFO] Building solution ($Configuration)..." -ForegroundColor Cyan
Push-Location $Root
try {
    & (Join-Path $PSScriptRoot "Build.bat") "--no-pause"
    if ($LASTEXITCODE -ne 0) {
        throw "Build.bat failed with exit code $LASTEXITCODE."
    }
}
finally {
    Pop-Location
}

$modules = @(
    @{
        Name         = "HtmlBase64Embedder"
        OutputDir    = Join-Path $Root "HtmlBase64Embedder\bin\$Configuration"
        AssemblyInfo = Join-Path $Root "HtmlBase64Embedder\Properties\AssemblyInfo.cs"
        NoticeFile   = Join-Path $PSScriptRoot "runtime-notice.txt"
    },
    @{
        Name         = "ChmGenerator"
        OutputDir    = Join-Path $Root "ChmGenerator\bin\$Configuration"
        AssemblyInfo = Join-Path $Root "ChmGenerator\Properties\AssemblyInfo.cs"
        NoticeFile   = Join-Path $PSScriptRoot "runtime-notice-chm.txt"
    },
    @{
        Name         = "FavIconMaker"
        OutputDir    = Join-Path $Root "FavIconMaker\bin\$Configuration\net8.0-windows"
        ProjectPath  = Join-Path $Root "FavIconMaker\FavIconMaker.csproj"
        NoticeFile   = Join-Path $PSScriptRoot "runtime-notice-favicon.txt"
    },
    @{
        Name         = "ChibiAnimeStudio"
        OutputDir    = Join-Path $Root "ChibiAnimeStudio\bin\$Configuration\net8.0-windows"
        ProjectPath  = Join-Path $Root "ChibiAnimeStudio\ChibiAnimeStudio.csproj"
        NoticeFile   = Join-Path $PSScriptRoot "runtime-notice-chibi.txt"
        ReadmePath   = Join-Path $Root "ChibiAnimeStudio\README.md"
    }
)

Stop-ProcessesUsingPublish
Remove-PathWithRetry -Path $Publish
New-Item -ItemType Directory -Path $Publish -Force | Out-Null

$versions = @{}

foreach ($module in $modules) {
    $name = $module.Name
    $version = Get-ProjectVersion -AssemblyInfoPath $module.AssemblyInfo -ProjectPath $module.ProjectPath
    $versions[$name] = $version

    $stageDir = Join-Path $Root "$name\obj\packaging\stage"
    $setupPath = Join-Path $Publish ("{0}_Setup_V{1}.exe" -f $name, $version)
    $zipPath = Join-Path $Publish ("{0}_V{1}.zip" -f $name, $version)

    Write-Host "[INFO] Packaging $name $version..." -ForegroundColor Cyan
    try {
        Copy-BuildOutput -SourceDir $module.OutputDir -StageDir $stageDir

        $moduleReadme = if ($module.ReadmePath) { $module.ReadmePath } else { $ReadmePath }
        if ($moduleReadme -and (Test-Path -LiteralPath $moduleReadme)) {
            Copy-Item -LiteralPath $moduleReadme -Destination (Join-Path $stageDir "README.md") -Force
        }
        Copy-Item -LiteralPath $module.NoticeFile -Destination (Join-Path $stageDir "运行说明.txt") -Force

        if ($name -eq "ChmGenerator") {
            Copy-Item -LiteralPath $HtmlHelpInstaller -Destination (Join-Path $stageDir "htmlhelp.exe") -Force
        }

        if (Test-Path -LiteralPath $zipPath) {
            Remove-Item -LiteralPath $zipPath -Force
        }
        Compress-Archive -Path (Join-Path $stageDir "*") -DestinationPath $zipPath -Force
        Write-Host "[OK] $zipPath" -ForegroundColor Green

        $issPath = Join-Path $PSScriptRoot "setup\$name.iss"
        & $InnoCompiler "/DAppVersion=$version" "/DStageDir=$stageDir" "/DOutputDir=$Publish" $issPath
        if ($LASTEXITCODE -ne 0) {
            throw "Inno Setup compilation failed for $name (ISCC exit code $LASTEXITCODE)."
        }
        if (-not (Test-Path -LiteralPath $setupPath)) {
            throw "Installer was not generated: $setupPath"
        }

        Write-Host "[OK] $setupPath" -ForegroundColor Green
    }
    finally {
        if (Test-Path -LiteralPath $stageDir) {
            Remove-PathWithRetry -Path $stageDir
        }
        $packagingRoot = Split-Path -Parent $stageDir
        if ((Test-Path -LiteralPath $packagingRoot) -and
            -not (Get-ChildItem -LiteralPath $packagingRoot -Force | Select-Object -First 1)) {
            Remove-Item -LiteralPath $packagingRoot -Force
        }
    }
}

Write-Host ""
Write-Host "Packaging completed. Final artifacts:" -ForegroundColor Green
Get-ChildItem -LiteralPath $Publish -File |
    ForEach-Object { Write-Host ("  " + $_.FullName) }

exit 0
