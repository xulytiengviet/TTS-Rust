# Local-browser Studio, no embedded browser. Installer must be strictly below 11,000,000 bytes.
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '../..')
$dist = Join-Path (Get-Location).Path 'dist'
$stage = Join-Path $dist 'stage'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force "$stage/runtime", "$stage/assets", "$stage/licenses" | Out-Null
cargo test --locked --workspace
if ($LASTEXITCODE) { throw 'Rust tests failed' }
cargo build --locked --release --bin vieneu
if ($LASTEXITCODE) { throw 'Rust build failed' }
Copy-Item 'target/release/vieneu.exe' $stage
Copy-Item 'assets/voices_v3_turbo.json' "$stage/assets/"
Copy-Item LICENSE "$stage/licenses/TTS-Rust-LICENSE.txt"
Copy-Item desktop/windows/README.md "$stage/README-Windows.md"

# Official CPU-only ORT, verify release digest when upstream provides one.
$ortVersion = '1.31.1'
$assetName = "onnxruntime-win-x64-$ortVersion.zip"
$release = Invoke-RestMethod "https://api.github.com/repos/microsoft/onnxruntime/releases/tags/v$ortVersion"
$asset = $release.assets | Where-Object name -EQ $assetName | Select-Object -First 1
if (!$asset) { throw "Official ORT release asset not found: $assetName" }
$zip = Join-Path $dist 'ort.zip'
Invoke-WebRequest $asset.browser_download_url -OutFile $zip
$digest = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
if ($asset.digest -and $asset.digest -ne "sha256:$digest") { throw 'ORT SHA256 mismatch' }
if (!$asset.digest) { Write-Warning 'Upstream does not publish a digest for this asset.' }
$unpacked = Join-Path $dist 'ort'
if (Test-Path $unpacked) { Remove-Item $unpacked -Recurse -Force }
Expand-Archive $zip $unpacked
Get-ChildItem $unpacked -Recurse -Filter 'onnxruntime*.dll' | Copy-Item -Destination "$stage/runtime/"
if (!(Test-Path "$stage/runtime/onnxruntime.dll")) { throw 'Missing ORT DLL' }
Get-ChildItem $unpacked -Recurse -File | Where-Object { $_.Name -match '^(LICENSE|ThirdPartyNotices)(\.txt)?$' } | ForEach-Object { Copy-Item $_.FullName "$stage/licenses/ORT-$($_.Name)" }

# App-local VC++ runtime from VS redistributable directory.
$pf86 = [Environment]::GetFolderPath('ProgramFilesX86')
$vswhere = "$pf86/Microsoft Visual Studio/Installer/vswhere.exe"
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Visual C++ redistributable directory not found' }
$redist = Get-ChildItem "$vs/VC/Redist/MSVC" -Directory | Where-Object { $_.Name -match '^\d+(\.\d+){1,3}$' } | Sort-Object { [version]$_.Name } -Descending | ForEach-Object { Get-ChildItem "$($_.FullName)/x64" -Directory -Filter 'Microsoft.VC*.CRT' -ErrorAction SilentlyContinue } | Select-Object -First 1
if (!$redist) { throw 'App-local VC++ CRT missing' }
Get-ChildItem $redist.FullName -File -Filter "*.dll" | Where-Object { $_.Name -match '^(msvcp140(?:_1|_2|_atomic_wait|_codecvt_ids)?|vcruntime140(?:_1|_threads)?|concrt140)\.dll$' } | Copy-Item -Destination $stage

# Original teal waveform icon stored in executable and installer.
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class IconHandle { [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr hIcon); }
'@
$bmp = [System.Drawing.Bitmap]::new(64,64)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([System.Drawing.Color]::Transparent)
$brush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(0,112,106))
$white = [System.Drawing.Pen]::new([System.Drawing.Color]::White,5)
$white.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$white.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$g.FillEllipse($brush,2,2,60,60)
$heights = @(12,24,36,24,12)
for ($i=0;$i -lt 5;$i++) { $x=16+8*$i;$h=$heights[$i];$g.DrawLine($white,[int]$x,[int](32-$h/2),[int]$x,[int](32+$h/2)) }
$handle = $bmp.GetHicon()
$icon = [System.Drawing.Icon]::FromHandle($handle)
$stream = [System.IO.File]::Create("$dist/studio.ico")
try { $icon.Save($stream) } finally { $stream.Dispose();$icon.Dispose();[IconHandle]::DestroyIcon($handle)|Out-Null;$white.Dispose();$brush.Dispose();$g.Dispose();$bmp.Dispose() }

$csc = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
if (!(Test-Path $csc)) { throw '.NET Framework compiler missing' }
$launcherSource = (Resolve-Path 'desktop\windows\Studio.cs').ProviderPath
$launcherManifest = (Resolve-Path 'desktop\windows\app.manifest').ProviderPath
$launcherExe = Join-Path $stage 'TTS-Rust.exe'
$launcherIcon = Join-Path $dist 'studio.ico'
& $csc /nologo /target:winexe /platform:x64 /optimize+ /warn:4 /codepage:65001 "/out:$launcherExe" "/win32icon:$launcherIcon" "/win32manifest:$launcherManifest" /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll $launcherSource
if ($LASTEXITCODE) { throw 'C# build failed' }
if ((Get-Item "$stage/TTS-Rust.exe").Length -gt 200000) { throw 'Launcher exceeds 200 KB budget' }
foreach ($test in @('--self-test','--headless-smoke')) {
    $p=Start-Process "$stage/TTS-Rust.exe" -ArgumentList $test -PassThru
    if (!$p.WaitForExit(30000)) { $p.Kill(); throw "Dashboard test timed out: $test" }
    if ($p.ExitCode -ne 0) { if (Test-Path "$stage/studio.log") { Get-Content "$stage/studio.log" }; throw "Dashboard test failed: $test / $($p.ExitCode)" }
}
& "$stage/vieneu.exe" --help
if ($LASTEXITCODE) { throw 'Rust smoke failed' }
$reply = '{"id":"ci","action":"unload"}' | & "$stage/vieneu.exe" worker --home $stage --model base --cpu
if ($LASTEXITCODE -or (($reply -join ' ') -notmatch '"event":"complete"')) { throw 'Worker stdio smoke failed' }

Remove-Item "$stage/studio.log", "$stage/studio-session.url" -Force -ErrorAction SilentlyContinue
# Optional Authenticode signing; real trusted publisher certificate required.
$cert = $null
function Sign-Artifact([string]$path) {
    if (!$cert) { return }
    & $signtool sign /sha1 $cert.Thumbprint /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $path
    if ($LASTEXITCODE) { throw "Signing failed: $path" }
    & $signtool verify /pa $path
    if ($LASTEXITCODE) { throw "Signature verification failed: $path" }
}
try {
    if ($env:WINDOWS_SIGN_PFX_BASE64) {
        $pfx = Join-Path $env:RUNNER_TEMP 'tts-rust-signing.pfx'
        try {
            [IO.File]::WriteAllBytes($pfx,[Convert]::FromBase64String($env:WINDOWS_SIGN_PFX_BASE64))
            $secure = ConvertTo-SecureString $env:WINDOWS_SIGN_PFX_PASSWORD -AsPlainText -Force
            $cert = Import-PfxCertificate -FilePath $pfx -CertStoreLocation Cert:\CurrentUser\My -Password $secure
        } finally { Remove-Item $pfx -Force -ErrorAction SilentlyContinue }
        $signtool = Get-ChildItem "$pf86/Windows Kits/10/bin" -Recurse -Filter signtool.exe | Where-Object { $_.Directory.Name -eq 'x64' } | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
        if (!$signtool) { throw 'SignTool not found' }
        Sign-Artifact "$stage/TTS-Rust.exe"
        Sign-Artifact "$stage/vieneu.exe"
    } else { Write-Warning 'Unsigned preview: Windows SmartScreen may warn. Do not disable security software.' }
    $iscc = "$pf86/Inno Setup 6/ISCC.exe"
    if (!(Test-Path $iscc)) { throw 'Inno Setup 6 not installed' }
    $setup = Join-Path $dist 'TTS-Rust-Studio-Setup-x64.exe'
    function Build-Installer {
        $setupScript = (Resolve-Path 'desktop\windows\setup.iss').ProviderPath
        & $iscc $setupScript
        if ($LASTEXITCODE) { throw 'Installer build failed' }
        Sign-Artifact $setup
    }
    $runtimeBundled = $true
    Build-Installer
    if ((Get-Item $setup).Length -ge 11000000) {
        Write-Host 'Full setup reached size cap; switch to lite setup with one-time official ORT download.'
        Get-ChildItem "$stage/runtime" -Filter 'onnxruntime*.dll' | Remove-Item -Force
        $runtimeBundled = $false
        Build-Installer
    }
    if ((Get-Item $setup).Length -ge 11000000) { throw 'Installer is not strictly below 11,000,000 bytes' }
} finally {
    if ($cert) { Remove-Item "Cert:\CurrentUser\My\$($cert.Thumbprint)" -ErrorAction SilentlyContinue }
}
if ((Get-Item $setup).Length -ge 11000000) { throw 'Setup violates 11 MB decimal budget' }

# Silent install/uninstall smoke test, run installed PE.
$smokeDir = Join-Path $env:RUNNER_TEMP 'tts-rust-install-smoke'
$p = Start-Process $setup -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOICONS',('/DIR="{0}"' -f $smokeDir)) -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Install smoke failed: $($p.ExitCode)" }
if ($runtimeBundled -and !(Test-Path "$smokeDir/runtime/onnxruntime.dll")) { throw 'Installed runtime missing' }
$p = Start-Process "$smokeDir/TTS-Rust.exe" -ArgumentList '--self-test' -Wait -PassThru
if ($p.ExitCode -ne 0) { throw 'Installed self-test failed' }
$p = Start-Process "$smokeDir/TTS-Rust.exe" -ArgumentList '--headless-smoke' -PassThru
if (!$p.WaitForExit(30000)) { $p.Kill(); throw 'Installed UI smoke timed out' }
if ($p.ExitCode -ne 0) { if (Test-Path "$smokeDir/studio.log") { Get-Content "$smokeDir/studio.log" }; throw 'Installed UI smoke failed' }
$uninstall = Get-ChildItem $smokeDir -Filter 'unins*.exe' | Select-Object -First 1
if (!$uninstall) {throw 'Uninstaller missing'}
Remove-Item "$smokeDir/studio.log", "$smokeDir/studio-session.url" -Force -ErrorAction SilentlyContinue
$p = Start-Process $uninstall.FullName -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART' -Wait -PassThru
if ($p.ExitCode -ne 0) {throw 'Uninstall smoke failed'}

$scan = 'Not run: Microsoft Defender unavailable or inactive on runner'
if ((Get-Command Get-MpComputerStatus -ErrorAction SilentlyContinue) -and (Get-MpComputerStatus).AntivirusEnabled) {
    Start-MpScan -ScanType CustomScan -ScanPath $dist
    $detected = @(Get-MpThreatDetection | Where-Object { $_.Resources -match [regex]::Escape($dist) })
    if ($detected.Count -gt 0) { throw 'Defender reported a detection in release directory' }
    $scan = 'Defender custom scan completed; no matching detection reported'
}
$sha = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
"$sha  TTS-Rust-Studio-Setup-x64.exe" | Set-Content "$dist/SHA256SUMS.txt" -Encoding ascii
[ordered]@{
    launcher_bytes=(Get-Item "$stage/TTS-Rust.exe").Length
    studio_frontend_bytes=(Get-ChildItem 'crates/vieneu-cli/src/server/studio' -File | Measure-Object Length -Sum).Sum
    installer_limit_bytes=11000000
    runtime_bundled=$runtimeBundled
    staged_uncompressed_bytes=(Get-ChildItem $stage -Recurse -File | Measure-Object Length -Sum).Sum
    installer_bytes=(Get-Item $setup).Length
    engine_bytes=(Get-Item "$stage/vieneu.exe").Length
    ort_version=$ortVersion
    ort_archive_sha256=$digest
    signature=(Get-AuthenticodeSignature $setup).Status.ToString()
    defender=$scan
    checks=@('Rust unit tests','launcher self-test','authenticated local browser HTTP smoke','worker stdio unload','install/uninstall smoke')
    weights_included=$false
    model_inference_test='Pending real CPU synthesis and clone test'
} | ConvertTo-Json -Depth 4 | Set-Content "$dist/build-report.json" -Encoding utf8
Write-Host "Installer complete: $setup ($((Get-Item $setup).Length) bytes; runtime bundled=$runtimeBundled)"
if ($env:GITHUB_STEP_SUMMARY) { Get-Content "$dist/build-report.json" | Add-Content $env:GITHUB_STEP_SUMMARY }
