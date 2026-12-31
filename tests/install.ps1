# 설치 → 실행 → 단축키로 캡처 → 종료 → 제거까지 실제로 해 봄
param([string]$Setup)
$ErrorActionPreference = 'Stop'
$dir = "$env:LOCALAPPDATA\Programs\LiteCapture"; $exe = "$dir\LiteCapture.exe"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
function Run($f, $a) { $q = Start-Process $f -ArgumentList $a -PassThru; if (-not $q.WaitForExit(60000)) { Write-Host "실패 60초 안에 끝나지 않음: $f $a"; Get-Process | Where-Object MainWindowTitle | Select-Object Name, MainWindowTitle | Out-Host; $q.Kill(); $script:bad = $true } }
function Ok($c, $n) { if ($c) { Write-Host "통과 $n" } else { Write-Host "실패 $n"; $script:bad = $true } }
Run (Resolve-Path $Setup).Path '/S'
Ok (Test-Path $exe) '설치됨'
Ok ((Get-ItemProperty $run).LiteCapture -like '*LiteCapture.exe" /tray') '자동 실행 등록'
Ok (Test-Path "$([Environment]::GetFolderPath('Programs'))\가벼운 캡처.lnk") '시작 메뉴 바로가기'
$p = Start-Process $exe -ArgumentList '/tray' -PassThru
Start-Sleep 4
Ok (-not $p.HasExited) '트레이로 실행'
Write-Host ("메모리 {0:N0} MB" -f ((Get-Process -Id $p.Id).PrivateMemorySize64 / 1MB))
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Namespace W -Name K -MemberDefinition '[DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, System.IntPtr e);'
[System.Windows.Forms.Clipboard]::Clear()
foreach ($k in 0x11, 0x12, 0x33) { [W.K]::keybd_event($k, 0, 0, [IntPtr]::Zero) }
foreach ($k in 0x33, 0x12, 0x11) { [W.K]::keybd_event($k, 0, 2, [IntPtr]::Zero) }
Start-Sleep 4
$img = [System.Windows.Forms.Clipboard]::GetImage()
Ok ($img -ne $null) "Ctrl+Alt+3 전체 화면 캡처 → 클립보드 $($img.Width)x$($img.Height)"
$b = New-Object System.Drawing.Bitmap ([System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Width), ([System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Height)
$g = [System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen(0, 0, 0, 0, $b.Size); New-Item -ItemType Directory -Force out/shots | Out-Null; $b.Save("$pwd\out\shots\9_설치후.png")
Start-Process $exe | Out-Null; Start-Sleep 2
Ok ((Get-Process LiteCapture).Count -eq 1 -or @(Get-Process LiteCapture).Count -eq 1) '두 번 실행해도 하나만'
Run $exe '/quit'
Start-Sleep 1
Ok ($p.HasExited) '종료 신호로 끝남'
$log = "$env:APPDATA\LiteCapture\error.log"
if (Test-Path $log) { Get-Content $log | Write-Host; Ok $false '오류 기록 없음' } else { Ok $true '오류 기록 없음' }
Run "$dir\uninstall.exe" "/S _?=$dir"
Ok (-not (Test-Path $exe)) '제거됨'
Ok (-not (Get-ItemProperty $run).LiteCapture) '자동 실행 해제'
if ($script:bad) { exit 1 }
