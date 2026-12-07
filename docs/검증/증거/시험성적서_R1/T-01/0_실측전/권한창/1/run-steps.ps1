[Console]::OutputEncoding = [Text.Encoding]::UTF8 ; $OutputEncoding = [Text.Encoding]::UTF8
# R1 T-01 pre-measurement check (gwonhan) - README steps 1-11 (ASCII only script)
$W = Join-Path $env:LOCALAPPDATA 'Temp\claude\s\387059471403\scratchpad\r1-gwonhan'
$ToolRoot = Join-Path $env:LOCALAPPDATA 'Temp\claude\s\409038419621\scratchpad\p17v3'
$NodeDir = Join-Path $ToolRoot 'node26\node-v26.14.0-win-x64'
$env:Path = $NodeDir + ';' + $env:Path
$env:PLAYWRIGHT_BROWSERS_PATH = Join-Path $ToolRoot 'browsers'
Set-Location -LiteralPath $W
$RunLog = Join-Path $W 'run-steps-out.txt'
function Write-Step([string]$s) { $line = (Get-Date -Format 'yyyy-MM-ddTHH:mm:ss.fffzzz') + ' | ' + $s ; $line ; Add-Content -LiteralPath $RunLog -Value $line -Encoding UTF8 }
function Test-Listen { [bool](Get-NetTCPConnection -LocalPort 18419 -State Listen -ErrorAction SilentlyContinue) }

Write-Step ('[ENV] PLAYWRIGHT_BROWSERS_PATH leaf = ' + (Split-Path -Leaf $env:PLAYWRIGHT_BROWSERS_PATH) + ' | browsers dir = ' + ((Get-ChildItem -LiteralPath $env:PLAYWRIGHT_BROWSERS_PATH -Directory | ForEach-Object Name) -join ','))
Write-Step ('[ENV] node resolved = ' + ((Get-Command node).Source -replace '^.*\\(node-v[^\\]+)\\node\.exe$', '$1\node.exe'))

# 1 hash
Get-FileHash -Algorithm SHA256 .\sample-server.mjs, .\probe.mjs | ForEach-Object { Write-Step ('[1] ' + $_.Hash.ToLower() + ' ' + (Split-Path -Leaf $_.Path)) }
# 2 versions
Write-Step ('[2] node --version = ' + (node --version))
Write-Step ('[2] playwright = ' + (node -e "console.log(require('playwright/package.json').version)"))
Write-Step ('[2] playwright-core = ' + (node -e "console.log(require('playwright-core/package.json').version)"))
# 3 port free
$l3 = Test-Listen ; Write-Step ('[3] 18419 listen = ' + $l3)
if ($l3) { Write-Step '[3] STOP port busy' ; exit 3 }
# 4 server
$tSrv = Get-Date
Start-Process -FilePath node -ArgumentList 'sample-server.mjs' -WorkingDirectory (Get-Location).Path -WindowStyle Hidden -RedirectStandardError .\server-err.txt
for ($i = 0; $i -lt 40; $i++) { if (Test-Listen) { break } ; Start-Sleep -Milliseconds 250 }
if (Test-Path .\server-log.jsonl) { Write-Step ('[4] server-log first = ' + (Get-Content -LiteralPath .\server-log.jsonl -TotalCount 1)) } else { Write-Step '[4] server-log missing' }
# 5 listen
Write-Step ('[5] 18419 listen = ' + (Test-Listen))
$srvProc = @(Get-CimInstance Win32_Process -Filter "Name='node.exe'" | Where-Object { $_.CommandLine -match 'sample-server\.mjs' })
Write-Step ('[5] sample-server node count = ' + $srvProc.Count + ' | pid = ' + (($srvProc | ForEach-Object ProcessId) -join ','))
# 6-7 probe (foreground of this script, stdout/stderr to files)
Write-Step '[6] probe start'
$p = Start-Process -FilePath node -ArgumentList '.\probe.mjs' -WorkingDirectory $W -NoNewWindow -Wait -PassThru -RedirectStandardOutput .\probe-stdout.txt -RedirectStandardError .\probe-stderr.txt
Write-Step ('[6] probe exit code = ' + $p.ExitCode)
Write-Step ('[7] probe-out tail = ' + ((Get-Content -LiteralPath .\out\probe-out.txt -Encoding UTF8 -Tail 2) -join ' || '))
# 8 wait server exit (240 s life)
for ($i = 0; $i -lt 70; $i++) { $last = Get-Content -LiteralPath .\server-log.jsonl -Tail 1 ; if ($last -match '"event":"exit"') { break } ; Start-Sleep -Seconds 5 }
Write-Step ('[8] server-log tail = ' + (Get-Content -LiteralPath .\server-log.jsonl -Tail 1) + ' | waited s = ' + [int]((Get-Date) - $tSrv).TotalSeconds)
Start-Sleep -Seconds 2
# 9 orphan node
Write-Step ('[9] orphan node (sample-server|probe) = ' + @(Get-CimInstance Win32_Process -Filter "Name='node.exe'" | Where-Object { $_.CommandLine -match 'sample-server\.mjs|probe\.mjs' }).Count)
# 10 orphan chrome
Write-Step ('[10] orphan chrome (chromium-1255) = ' + @(Get-CimInstance Win32_Process -Filter "Name='chrome.exe'" | Where-Object { $_.ExecutablePath -match 'chromium-1255' }).Count)
# 11 port
Write-Step ('[11] 18419 listen = ' + (Test-Listen))
Write-Step '[DONE]'
