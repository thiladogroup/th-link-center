param(
  [string]$ManualExtensionId = ""
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$HostName = "com.th.linkcenter.explorer"

# Cai dat vao thu muc co dinh %LOCALAPPDATA%\THLinkCenter\Bridge de khong bi mat khi cap nhat tien ich
$BridgeDir = Join-Path $env:LOCALAPPDATA "THLinkCenter\Bridge"
if (-not (Test-Path $BridgeDir)) {
  New-Item -Path $BridgeDir -ItemType Directory -Force | Out-Null
}

$SourceCs = Join-Path $ScriptDir "THExplorerHost.cs"
$CsFile = Join-Path $BridgeDir "THExplorerHost.cs"
if (Test-Path $SourceCs) {
  Copy-Item -LiteralPath $SourceCs -Destination $CsFile -Force
}

$ExeFile = Join-Path $BridgeDir "THExplorerHost.exe"
$BatFallback = Join-Path $BridgeDir "THExplorerHost.bat"
$PsFallback = Join-Path $BridgeDir "THExplorerHost.ps1"
$ManifestFile = Join-Path $BridgeDir "$HostName.json"

Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host "  TH LINK CENTER - WINDOWS EXPLORER BRIDGE SETUP (v1.6)   " -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host ""

# Dung tien trinh THExplorerHost dang chay (neu co) truoc khi cap nhat
Get-Process -Name "THExplorerHost" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

# 1. Bien dich THExplorerHost.exe (khong cua so den, ho tro Ping + File/Folder Picker + Open Explorer)
$HostBinaryPath = ""
$CscCandidates = @(
  "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
  "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
)
$CscExe = $CscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1

if ($CscExe -and (Test-Path $CsFile)) {
  Write-Host "[1/3] Compiling THExplorerHost.exe (v1.6)..." -ForegroundColor Yellow
  & $CscExe /nologo /optimize+ /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:"$ExeFile" "$CsFile" | Out-Null
  if (Test-Path $ExeFile) {
    $HostBinaryPath = $ExeFile
    Write-Host "      -> Created: $ExeFile" -ForegroundColor Green
  }
}

# Fallback PowerShell neu may khong co csc.exe
if (-not $HostBinaryPath) {
  Write-Host "[1/3] Creating PowerShell fallback bridge..." -ForegroundColor Yellow
  @'
Add-Type -AssemblyName System.Windows.Forms
$stdin = [System.Console]::OpenStandardInput()
$lenBytes = New-Object byte[] 4
if ($stdin.Read($lenBytes, 0, 4) -ne 4) { exit }
$len = [System.BitConverter]::ToInt32($lenBytes, 0)
if ($len -le 0) { exit }
$buf = New-Object byte[] $len
$offset = 0
while ($offset -lt $len) {
  $r = $stdin.Read($buf, $offset, $len - $offset)
  if ($r -le 0) { break }
  $offset += $r
}
$json = [System.Text.Encoding]::UTF8.GetString($buf)
$obj = $json | ConvertFrom-Json
$act = if ($obj.action) { [string]$obj.action } else { "open_in_explorer" }

if ($act -eq "ping") {
  $resp = (@{ ok = $true; bridge = $true; version = "1.6"; machineName = [string]$env:COMPUTERNAME; capabilities = @("open_in_explorer","pick_file","pick_folder","open_unc","compact_window","dedup_window","close_explorer","check_paths","picker_align") } | ConvertTo-Json -Compress)
} elseif ($act -eq "list_tracked_explorer") {
  $resp = '{"ok":true,"bridge":true,"version":"1.6","count":0}'
} elseif ($act -eq "close_tracked_explorer") {
  $resp = '{"ok":true,"bridge":true,"version":"1.6","closedCount":0}'
} elseif ($act -eq "check_paths") {
  $resArr = @()
  if ($obj.paths) {
    foreach ($p in $obj.paths) {
      $ps = [string]$p
      if ($ps -match '^[a-zA-Z]:') {
        $resArr += $(if (Test-Path -LiteralPath $ps) { 1 } else { 0 })
      } else {
        $resArr += -1
      }
    }
  }
  $resp = (@{ ok = $true; bridge = $true; version = "1.6"; machineName = [string]$env:COMPUTERNAME; results = $resArr } | ConvertTo-Json -Compress)
} elseif ($act -eq "pick_local_path" -or $act -eq "pick_file" -or $act -eq "pick_folder") {
  $isFolder = ($obj.mode -eq "folder") -or ($act -eq "pick_folder")
  if ($isFolder) {
    $fbd = New-Object System.Windows.Forms.FolderBrowserDialog
    $fbd.ShowNewFolderButton = $true
    if ($obj.title) { $fbd.Description = [string]$obj.title }
    if ($fbd.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK -and $fbd.SelectedPath) {
      $p = $fbd.SelectedPath
      $n = Split-Path -Leaf $p
      if (-not $n) { $n = $p }
      $resp = (@{ ok = $true; bridge = $true; cancelled = $false; isFolder = $true; path = $p; name = $n } | ConvertTo-Json -Compress)
    } else {
      $resp = '{"ok":false,"bridge":true,"cancelled":true}'
    }
  } else {
    $ofd = New-Object System.Windows.Forms.OpenFileDialog
    $ofd.Filter = "All files (*.*)|*.*"
    if ($obj.title) { $ofd.Title = [string]$obj.title }
    if ($ofd.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK -and $ofd.FileName) {
      $p = $ofd.FileName
      $n = [System.IO.Path]::GetFileName($p)
      $resp = (@{ ok = $true; bridge = $true; cancelled = $false; isFolder = $false; path = $p; name = $n } | ConvertTo-Json -Compress)
    } else {
      $resp = '{"ok":false,"bridge":true,"cancelled":true}'
    }
  }
} elseif ($obj.filePath -and (Test-Path -LiteralPath $obj.filePath -PathType Leaf)) {
  $cleanF = ([string]$obj.filePath).TrimEnd('\')
  Start-Process "explorer.exe" -ArgumentList "/select,`"$cleanF`""
  $resp = '{"ok":true,"bridge":true,"version":"1.6"}'
} elseif ($obj.filePath -and (Test-Path -LiteralPath $obj.filePath -PathType Container)) {
  $cleanD = ([string]$obj.filePath).TrimEnd('\')
  Start-Process "explorer.exe" -ArgumentList "`"$cleanD`""
  $resp = '{"ok":true,"bridge":true,"version":"1.6"}'
} elseif ($obj.folderPath -and (Test-Path -LiteralPath $obj.folderPath)) {
  $cleanD = if ($obj.folderPath -match '^[a-zA-Z]:\\$') { [string]$obj.folderPath } else { ([string]$obj.folderPath).TrimEnd('\') }
  Start-Process "explorer.exe" -ArgumentList "`"$cleanD`""
  $resp = '{"ok":true,"bridge":true,"version":"1.6"}'
} elseif ($obj.folderPath -match '^\\\\[^\\/]+') {
  $cleanUnc = ([string]$obj.folderPath).TrimEnd('\')
  Start-Process "explorer.exe" -ArgumentList "`"$cleanUnc`""
  $resp = '{"ok":true,"bridge":true,"version":"1.6"}'
} elseif ($obj.filePath -match '^\\\\[^\\/]+') {
  $cleanUnc = ([string]$obj.filePath).TrimEnd('\')
  Start-Process "explorer.exe" -ArgumentList "`"$cleanUnc`""
  $resp = '{"ok":true,"bridge":true,"version":"1.6"}'
} else {
  $resp = '{"ok":false,"bridge":true,"version":"1.6","error":"Path not found"}'
}
$outBytes = [System.Text.Encoding]::UTF8.GetBytes($resp)
$outLen = [System.BitConverter]::GetBytes($outBytes.Length)
$stdout = [System.Console]::OpenStandardOutput()
$stdout.Write($outLen, 0, 4)
$stdout.Write($outBytes, 0, $outBytes.Length)
$stdout.Flush()
'@ | Set-Content -Path $PsFallback -Encoding UTF8

  "@echo off`r`npowershell.exe -NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File `"%~dp0THExplorerHost.ps1`"`r`n" | Set-Content -Path $BatFallback -Encoding ASCII
  $HostBinaryPath = $BatFallback
  Write-Host "      -> Created: $BatFallback" -ForegroundColor Green
}

# 2. Tu dong tim Extension ID cua TH Link Center tren Chrome / Edge / Brave / CocCoc
Write-Host "[2/3] Detecting TH Link Center Extension ID..." -ForegroundColor Yellow
$FoundIds = New-Object System.Collections.Generic.HashSet[string]

if ($ManualExtensionId -match '^[a-p]{32}$') {
  [void]$FoundIds.Add($ManualExtensionId.ToLower())
}

$NormScriptDir = $ScriptDir.TrimEnd('\').ToLower()
$BrowserDataDirs = @(
  (Join-Path $env:LOCALAPPDATA "Google\Chrome\User Data"),
  (Join-Path $env:LOCALAPPDATA "Microsoft\Edge\User Data"),
  (Join-Path $env:LOCALAPPDATA "BraveSoftware\Brave-Browser\User Data"),
  (Join-Path $env:LOCALAPPDATA "CocCoc\Browser\User Data")
)

foreach ($UserDataDir in $BrowserDataDirs) {
  if (-not (Test-Path $UserDataDir)) { continue }
  $PrefFiles = Get-ChildItem -Path $UserDataDir -Directory -ErrorAction SilentlyContinue | ForEach-Object {
    @(
      (Join-Path $_.FullName "Preferences"),
      (Join-Path $_.FullName "Secure Preferences")
    )
  } | Where-Object { Test-Path $_ }

  foreach ($pf in $PrefFiles) {
    try {
      $raw = Get-Content -LiteralPath $pf -Raw -Encoding UTF8
      $data = $raw | ConvertFrom-Json
      if ($data.extensions -and $data.extensions.settings) {
        foreach ($prop in $data.extensions.settings.PSObject.Properties) {
          $extId = $prop.Name
          if ($extId -notmatch '^[a-p]{32}$') { continue }
          $cfg = $prop.Value
          $extPath = if ($cfg.path) { $cfg.path.TrimEnd('\').ToLower() } else { "" }
          $extName = if ($cfg.manifest -and $cfg.manifest.name) { $cfg.manifest.name } else { "" }
          if ($extPath -eq $NormScriptDir -or $extName -eq "TH Link Center") {
            [void]$FoundIds.Add($extId.ToLower())
          }
        }
      }
    } catch {
      # Skip invalid JSON profile
    }
  }
}

if ($FoundIds.Count -eq 0) {
  Write-Host ""
  Write-Host "Could not auto-detect Extension ID (extension may not be loaded yet)." -ForegroundColor DarkYellow
  Write-Host "Open chrome://extensions/ -> Copy the 32-character ID of TH Link Center." -ForegroundColor Gray
  $userInput = Read-Host "Paste Extension ID (32 chars) and press Enter"
  $userInput = $userInput.Trim().ToLower()
  if ($userInput -match '^[a-p]{32}$') {
    [void]$FoundIds.Add($userInput)
  } else {
    Write-Host "ERROR: Invalid Extension ID (must be 32 letters a-p)." -ForegroundColor Red
    exit 1
  }
}

foreach ($id in $FoundIds) {
  Write-Host "      -> Authorized ID: $id" -ForegroundColor Green
}

# 3. Ghi Manifest & dang ky Native Messaging cho Chrome, Edge, Brave, CocCoc (HKCU - khong can Admin)
Write-Host "[3/3] Registering Native Messaging Host (HKCU)..." -ForegroundColor Yellow
$AllowedOrigins = @()
foreach ($id in $FoundIds) {
  $AllowedOrigins += "chrome-extension://$id/"
}

$ManifestObj = [ordered]@{
  name = $HostName
  description = "TH Link Center - Windows File Explorer & Local Picker Bridge"
  path = $HostBinaryPath
  type = "stdio"
  allowed_origins = $AllowedOrigins
}

$ManifestJson = $ManifestObj | ConvertTo-Json -Depth 4
[System.IO.File]::WriteAllText($ManifestFile, $ManifestJson, (New-Object System.Text.UTF8Encoding($false)))

$RegTargets = @(
  "HKCU:\Software\Google\Chrome\NativeMessagingHosts\$HostName",
  "HKCU:\Software\Microsoft\Edge\NativeMessagingHosts\$HostName",
  "HKCU:\Software\BraveSoftware\Brave-Browser\NativeMessagingHosts\$HostName",
  "HKCU:\Software\CocCoc\Browser\NativeMessagingHosts\$HostName"
)

foreach ($RegPath in $RegTargets) {
  if (-not (Test-Path $RegPath)) {
    New-Item -Path $RegPath -Force | Out-Null
  }
  Set-ItemProperty -Path $RegPath -Name "(Default)" -Value $ManifestFile
}

Write-Host ""
Write-Host "SUCCESS! TH Link Center Bridge (v1.6) is active." -ForegroundColor Green
Write-Host "Return to your browser - TH Link Center will auto-detect the bridge immediately!" -ForegroundColor Cyan
Write-Host ""
