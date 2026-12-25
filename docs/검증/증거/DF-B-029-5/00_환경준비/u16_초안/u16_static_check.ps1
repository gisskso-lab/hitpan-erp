# u16_static_check.ps1 - u16 chunk static check (dev PC , read only) : BOM , CR , backslash-u , prod address words , URL hosts , exit , empty catch ,
# case-insensitive operators , case-only variable names , parser , node --check , non-ASCII in js . output = key=value
param([string]$Dir, [string]$NodeExe = 'node')
$out = New-Object 'System.Collections.Generic.List[string]'
$bad = 0
$ps = Join-Path $Dir 'u16_measure.ps1'
$js = Join-Path $Dir 'u16_bo.js'
foreach ($f in @($ps, $js)) {
    $b = [IO.File]::ReadAllBytes($f)
    $t = [Text.Encoding]::UTF8.GetString($b)
    $n = Split-Path -Leaf $f
    $out.Add($n + ' sha256=' + (Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash.ToLowerInvariant() + ' bytes=' + $b.Length + ' lines=' + ($t.Split([char]10).Count - 1))
    $bom = ($b.Length -ge 3 -and $b[0] -eq 0xEF -and $b[1] -eq 0xBB -and $b[2] -eq 0xBF)
    $out.Add($n + ' bom=' + $bom)
    $cr = @($b | Where-Object { $_ -eq 13 }).Count; $out.Add($n + ' cr=' + $cr); if ($cr) { $bad++ }
    $bu = ([regex]::Matches($t, '\\u[0-9a-fA-F]{4}')).Count; $bp = ([regex]::Matches($t, '\\u')).Count - $bu; $out.Add($n + ' backslash_u_hex4=' + $bu + ' backslash_u_other(path like C:\R1\u15)=' + $bp); if ($bu) { $bad++ }
    $pw = ([regex]::Matches($t, 'hitpan\.kr|back\.hitpan|landing\.hitpan|https://')).Count; $out.Add($n + ' prod_or_https_words=' + $pw); if ($pw) { $bad++ }
    $hosts = @([regex]::Matches($t, '(?:https?|wss?)://[^/''"\s:]+') | ForEach-Object { $_.Value } | Sort-Object -Unique)
    $out.Add($n + ' url_hosts=' + ($hosts -join ','))
    foreach ($h in $hosts) { if (-not $h.EndsWith('//127.0.0.1', [StringComparison]::Ordinal)) { $bad++; $out.Add($n + ' BAD_host=' + $h) } }
    $ec = ([regex]::Matches($t, 'catch\s*\{\s*\}')).Count; $out.Add($n + ' empty_catch=' + $ec); if ($ec) { $bad++ }
}
$tp = [IO.File]::ReadAllText($ps)
$bomOk = ([IO.File]::ReadAllBytes($ps))[0] -eq 0xEF; if (-not $bomOk) { $bad++ }
$tok = $null; $err = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($ps, [ref]$tok, [ref]$err)
$out.Add('ps parse_errors=' + $err.Count); if ($err.Count) { $bad++ }
$ex = @($tok | Where-Object { $_.Kind -eq 'Exit' }).Count; $out.Add('ps exit_keyword=' + $ex); if ($ex) { $bad++ }
$ci = @($tok | Where-Object { $_.Kind -eq 'Parameter' -or $_.TokenFlags -band [System.Management.Automation.Language.TokenFlags]::BinaryOperator } | Where-Object { $_.Text -cmatch '^-(eq|ne|gt|ge|lt|le|match|notmatch|like|notlike|replace|contains|notcontains|in|notin|split|ieq|ine|imatch|ilike|ireplace)$' } | ForEach-Object { $_.Text } | Group-Object | ForEach-Object { $_.Name + 'x' + $_.Count })
$out.Add('ps ci_operators=' + ($ci -join ','))
$strCi = @($tok | Where-Object { $_.Text -cmatch '^-(match|notmatch|like|notlike|replace|contains|notcontains|in|notin|split|ieq|ine|imatch|ilike|ireplace)$' }).Count
$out.Add('ps ci_string_operators=' + $strCi); if ($strCi) { $bad++ }
$eqLines = @($tok | Where-Object { $_.Text -cmatch '^-(eq|ne)$' } | ForEach-Object { $_.Extent.StartLineNumber })
$eqStr = 0
foreach ($ln in $eqLines) { $line = $tp.Split([char]10)[$ln - 1]; if ($line -cmatch "-(eq|ne) +['""]") { $eqStr++; $out.Add('ps BAD_eq_string_line=' + $ln) } }
$out.Add('ps eq_ne_with_string_literal=' + $eqStr); if ($eqStr) { $bad++ }
$vars = @($tok | Where-Object { $_.Kind -eq 'Variable' } | ForEach-Object { $_.Name } | Sort-Object -Unique -CaseSensitive)
$coll = @($vars | Group-Object { $_.ToLowerInvariant() } | Where-Object { @($_.Group | Sort-Object -Unique -CaseSensitive).Count -gt 1 } | ForEach-Object { ($_.Group | Sort-Object -Unique -CaseSensitive) -join '/' })
$out.Add('ps variables=' + $vars.Count + ' case_only_collisions=' + $coll.Count + ' ' + ($coll -join ';')); if ($coll.Count) { $bad++ }
$secretUse = @($tp.Split([char]10) | Where-Object { $_.Contains('$SecretFile') } | ForEach-Object { $_.Trim() })
$secretRead = @($secretUse | Where-Object { $_ -cmatch 'Get-Content|ReadAll|StreamReader' }).Count
$out.Add('ps secretfile_lines=' + $secretUse.Count + ' secretfile_content_reads=' + $secretRead); if ($secretRead) { $bad++ }
$verdict = ([regex]::Matches($tp + [IO.File]::ReadAllText($js), '\b(PASS|FAIL|Pass|Fail)\b')).Count
$out.Add('verdict_words=' + $verdict); if ($verdict) { $bad++ }
$last = @($tp.TrimEnd().Split([char]10))[-1].Trim()
$out.Add('ps last_line=' + $last)
& $NodeExe --check $js 2>$null; $out.Add('js node_check_exit=' + $LASTEXITCODE); if ($LASTEXITCODE -ne 0) { $bad++ }
$na = @([IO.File]::ReadAllBytes($js) | Where-Object { $_ -gt 127 }).Count; $out.Add('js non_ascii_bytes=' + $na); if ($na) { $bad++ }
$out.Add('STATIC_bad_total=' + $bad)
$out.ToArray()
