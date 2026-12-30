param([switch]$UseExistingEngine, [switch]$Test, [switch]$WithGlass)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
 $fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
 $csc=Join-Path $fx 'csc.exe'
 $bin=Join-Path $PSScriptRoot 'bin'
 [void][IO.Directory]::CreateDirectory($bin)
 if (!$UseExistingEngine) {
    if (!(Get-Command blood.exe -ErrorAction SilentlyContinue)) {
        $env:Path += ';' + [Environment]::GetEnvironmentVariable('Path','User')
    }
    if (!$env:BLOOD_CC) { $env:BLOOD_CC=[Environment]::GetEnvironmentVariable('BLOOD_CC','User') }
    Push-Location engine
    try {
        blood test
        if ($LASTEXITCODE) {throw 'Blood test failed'}
        blood check
        if ($LASTEXITCODE) {throw 'Blood check failed'}
        blood lint
        if ($LASTEXITCODE) {throw 'Blood lint failed'}
        blood build spotcore --release --emit cdylib --emit-header spotcore.h -o spotcore.dll
        if ($LASTEXITCODE) {throw 'Blood build failed'}
    } finally {Pop-Location}
 }
 Copy-Item -LiteralPath 'engine/spotcore.dll' -Destination $bin
 if ($WithGlass) {
    $target = if ($env:CARGO_TARGET_DIR) { $env:CARGO_TARGET_DIR } else { Join-Path $PSScriptRoot 'glass/target' }
    $triple = 'x86_64-pc-windows-msvc'
    $cargoArgs = @('--manifest-path','glass/Cargo.toml','--locked','--release','--target-dir',$target,
        '--target',$triple,'--config','glass/release.toml')
    if ($Test) {
        cargo test @cargoArgs --lib
        if ($LASTEXITCODE){throw 'HyperGlass tests failed'}
    }
    cargo build @cargoArgs
    if ($LASTEXITCODE){throw 'HyperGlass build failed'}
    Copy-Item -LiteralPath (Join-Path $target "$triple/release/lumen_glass.dll") -Destination $bin
 }
 & $csc /nologo /target:exe /r:System.Drawing.dll /out:bin/MakeIcon.exe Icon.cs
 if ($LASTEXITCODE){throw 'Icon generator failed'}
 & ./bin/MakeIcon.exe
 if($LASTEXITCODE){throw 'Icon generation failed'}
 $common=@('/nologo','/codepage:65001','/platform:x64','/unsafe+','/optimize+','/warn:4','/win32manifest:app.manifest','/win32icon:Lumen.ico',
  "/lib:$fx\WPF",'/r:WindowsBase.dll','/r:PresentationCore.dll','/r:PresentationFramework.dll','/r:System.Xaml.dll',
  '/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/resource:Lumen.xaml,Lumen.xaml','Host.cs','I18n.cs','Launcher.cs','Index.cs','LocalApps.cs','AppIcons.cs','View.cs','Palette.cs','AppearanceControls.cs','HyperGlass.cs','Motion.cs')
 foreach($locale in Get-ChildItem -LiteralPath 'languages' -Filter '*.txt' -File | Sort-Object Name){
    $common += "/resource:languages/$($locale.Name),Lang.$($locale.Name)"
 }
 & $csc /target:winexe /main:Lumen.Host /out:bin/Lumen.exe @common
 if ($LASTEXITCODE){throw 'Lumen build failed'}
 if($Test){
    & $csc /target:exe /main:Lumen.Test /out:bin/Test.exe /r:Microsoft.CSharp.dll @common Test.cs
    if ($LASTEXITCODE){throw 'Test build failed'}
    & ./bin/Test.exe
    if ($LASTEXITCODE){throw 'Window smoke test failed'}
    & $csc /nologo /target:exe /platform:x64 /codepage:65001 /out:bin/IndexCheck.exe Index.cs LocalApps.cs (Resolve-Path -LiteralPath 'indextest/Smoke.cs').Path
    if ($LASTEXITCODE){throw 'Index test build failed'}
    & $csc /nologo /target:exe /platform:x64 /codepage:65001 /out:bin/InteropCheck.exe (Resolve-Path -LiteralPath 'engine/tests/InteropTest.cs').Path
    if ($LASTEXITCODE){throw 'Interop test build failed'}
    Push-Location $bin
    try {
        & ./IndexCheck.exe
        if ($LASTEXITCODE){throw 'Index smoke test failed'}
        & ./InteropCheck.exe
        if ($LASTEXITCODE){throw 'DLL interop test failed'}
    } finally {Pop-Location}
 }
} finally {Pop-Location}
