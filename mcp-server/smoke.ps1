#requires -Version 7
<#
.SYNOPSIS
  Smoke test of the DialogKit stdio MCP server in local mode.
.DESCRIPTION
  Copies demo/content to a temp folder, starts the server on it, sends initialize, tools/list, dialog_validate,
  dialog_sim_start (mara_main) and one dialog_sim_choose, prints the results and fails on any error.
#>
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$content = Join-Path ([IO.Path]::GetTempPath()) ("dialogkit-smoke-" + [Guid]::NewGuid().ToString('N'))
Copy-Item -Recurse (Join-Path $repo 'demo/content') $content

dotnet build (Join-Path $repo 'mcp-server/DialogKit.Mcp') --nologo -v quiet | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'build failed' }

$psi = [Diagnostics.ProcessStartInfo]::new('dotnet')
foreach ($a in @('run', '--no-build', '--project', (Join-Path $repo 'mcp-server/DialogKit.Mcp'))) { $psi.ArgumentList.Add($a) }
$psi.RedirectStandardInput = $true
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$psi.UseShellExecute = $false
$psi.Environment['DIALOGKIT_CONTENT_DIR'] = $content
$psi.Environment['DIALOGKIT_AI_PROVIDER'] = 'mock'
$proc = [Diagnostics.Process]::Start($psi)
$stderr = $proc.StandardError.ReadToEndAsync()

$script:nextId = 0
function Send([string]$method, $params = @{}) {
    $script:nextId++
    $request = @{ jsonrpc = '2.0'; id = $script:nextId; method = $method; params = $params } | ConvertTo-Json -Depth 20 -Compress
    $proc.StandardInput.WriteLine($request)
    $proc.StandardInput.Flush()
    $line = $proc.StandardOutput.ReadLine()
    if ($null -eq $line) { throw "server closed the connection (stderr: $($stderr.Result))" }
    $response = $line | ConvertFrom-Json -Depth 50
    if ($response.error) { throw "$method failed: $($response.error.message)" }
    return $response.result
}

function CallTool([string]$name, $arguments = @{}) {
    $result = Send 'tools/call' @{ name = $name; arguments = $arguments }
    if ($result.isError) { throw "$name returned an error: $($result.content[0].text)" }
    return $result.structuredContent
}

try {
    $init = Send 'initialize' @{ protocolVersion = '2025-06-18'; capabilities = @{}; clientInfo = @{ name = 'smoke'; version = '1' } }
    Write-Host "initialize: $($init.serverInfo.name) $($init.serverInfo.version), protocol $($init.protocolVersion)"
    $proc.StandardInput.WriteLine('{"jsonrpc":"2.0","method":"notifications/initialized"}')

    $tools = (Send 'tools/list').tools
    Write-Host "tools/list: $($tools.Count) tools"
    if ($tools.Count -lt 30) { throw 'too few tools' }

    $validate = CallTool 'dialog_validate'
    Write-Host "dialog_validate: $($validate.issue_count) issue(s), $($validate.error_count) error(s)"
    if ($validate.error_count -gt 0) { throw 'demo content has validation errors' }

    $start = CallTool 'dialog_sim_start' @{ graph = 'mara_main' }
    Write-Host "dialog_sim_start: $($start.step.kind) at '$($start.step.node)': $($start.step.text)"

    $step = $start.step
    while ($step.kind -eq 'line') { $step = (CallTool 'dialog_sim_advance').step }
    if ($step.kind -ne 'choice') { throw "expected a choice, got $($step.kind)" }
    $option = $step.options | Where-Object enabled | Select-Object -First 1
    Write-Host "choice at '$($step.node)': $(($step.options | ForEach-Object { $_.id }) -join ', ')"

    $next = CallTool 'dialog_sim_choose' @{ option = $option.id }
    Write-Host "dialog_sim_choose '$($option.id)': $($next.step.kind) at '$($next.step.node)'"
    Write-Host 'SMOKE OK'
}
finally {
    try { $proc.StandardInput.Close() } catch { }
    if (-not $proc.WaitForExit(5000)) { $proc.Kill() }
    Remove-Item -Recurse -Force $content -ErrorAction SilentlyContinue
}
