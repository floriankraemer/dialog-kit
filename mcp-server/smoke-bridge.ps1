#requires -Version 7
<#
.SYNOPSIS
  Smoke test of the bridge path: stdio MCP server in forward mode -> line bridge in headless Godot.
.DESCRIPTION
  Copies demo/content to a temp folder, starts headless Godot on tests/godot/bridge_host.tscn (a LineBridgeServer plus
  DialogToolHost over that folder) with DIALOGKIT_MCP_PORT set, then starts the stdio server with the same port and sends
  initialize, tools/list, dialog_validate and dialog_sim_start for mara_main. Stops only the processes it started.
  Set GODOT_EXE to the Godot 4.8 console executable (default: M:/Godot_v4.8-rc2_mono_win64/Godot_v4.8-rc2_mono_win64_console.exe).
#>
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$godot = if ($env:GODOT_EXE) { $env:GODOT_EXE } else { 'M:/Godot_v4.8-rc2_mono_win64/Godot_v4.8-rc2_mono_win64_console.exe' }
if (-not (Test-Path $godot)) { throw "Godot not found at $godot (set GODOT_EXE)" }
$content = Join-Path ([IO.Path]::GetTempPath()) ("dialogkit-smoke-bridge-" + [Guid]::NewGuid().ToString('N'))
Copy-Item -Recurse (Join-Path $repo 'demo/content') $content

# A free loopback port.
$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
$listener.Start(); $port = $listener.LocalEndpoint.Port; $listener.Stop()

dotnet build (Join-Path $repo 'DialogKit.csproj') --nologo -v quiet | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Godot project build failed' }
dotnet build (Join-Path $repo 'mcp-server/DialogKit.Mcp') --nologo -v quiet | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'server build failed' }

function New-Psi([string]$file, [string[]]$arguments) {
    $psi = [Diagnostics.ProcessStartInfo]::new($file)
    foreach ($a in $arguments) { $psi.ArgumentList.Add($a) }
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.UseShellExecute = $false
    $psi.Environment['DIALOGKIT_MCP_PORT'] = "$port"
    $psi.Environment['DIALOGKIT_CONTENT_DIR'] = $content
    $psi.Environment['DIALOGKIT_HOST_SECONDS'] = '90'
    return $psi
}

$host_ = $null; $proc = $null
try {
    $host_ = [Diagnostics.Process]::Start((New-Psi $godot @('--headless', '--path', $repo, 'res://tests/godot/bridge_host.tscn')))
    $hostOut = $host_.StandardOutput.ReadToEndAsync()
    $null = $host_.StandardError.ReadToEndAsync()
    # Wait until the bridge accepts connections.
    $ready = $false
    for ($i = 0; $i -lt 150 -and -not $ready; $i++) {
        if ($host_.HasExited) { throw "Godot exited early (code $($host_.ExitCode))" }
        try { $c = [Net.Sockets.TcpClient]::new('127.0.0.1', $port); $c.Dispose(); $ready = $true } catch { Start-Sleep -Milliseconds 200 }
    }
    if (-not $ready) { throw 'bridge did not come up' }
    Write-Host "bridge host up on 127.0.0.1:$port"

    $proc = [Diagnostics.Process]::Start((New-Psi 'dotnet' @('run', '--no-build', '--project', (Join-Path $repo 'mcp-server/DialogKit.Mcp'))))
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

    $init = Send 'initialize' @{ protocolVersion = '2025-06-18'; capabilities = @{}; clientInfo = @{ name = 'smoke-bridge'; version = '1' } }
    Write-Host "initialize: $($init.serverInfo.name) $($init.serverInfo.version)"
    $proc.StandardInput.WriteLine('{"jsonrpc":"2.0","method":"notifications/initialized"}')

    $tools = (Send 'tools/list').tools
    Write-Host "tools/list: $($tools.Count) tools (from the bridge)"
    if ($tools.Count -lt 30) { throw 'too few tools' }

    $validate = CallTool 'dialog_validate'
    Write-Host "dialog_validate: $($validate.issue_count) issue(s), $($validate.error_count) error(s)"
    if ($validate.error_count -gt 0) { throw 'demo content has validation errors' }

    $start = CallTool 'dialog_sim_start' @{ graph = 'mara_main' }
    Write-Host "dialog_sim_start: $($start.step.kind) at '$($start.step.node)': $($start.step.text)"
    if ($start.step.kind -ne 'line') { throw "expected a line, got $($start.step.kind)" }
    Write-Host 'SMOKE OK'
}
finally {
    foreach ($p in @($proc, $host_)) {
        if ($null -ne $p) {
            try { if (-not $p.HasExited) { try { $p.StandardInput.Close() } catch { }; if (-not $p.WaitForExit(3000)) { $p.Kill($true) } } } catch { }
        }
    }
    Remove-Item -Recurse -Force $content -ErrorAction SilentlyContinue
}
