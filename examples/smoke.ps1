$ErrorActionPreference='Stop'
$cli=Join-Path $PSScriptRoot '..\dist\amber.exe'
if (-not (Test-Path -LiteralPath $cli)) { throw 'Build AmberToolbox first.' }
$meta=& $cli describe --json | ConvertFrom-Json
if($meta.schemaVersion -ne '1' -or $meta.modules.Count -ne 15 -or $meta.commands.check -notmatch '--share') { throw 'Bad schema.' }
$data=& $cli scan --section cpu,memory --json | ConvertFrom-Json
if($data.sections.cpu.status -ne 'ok'){throw 'No CPU data.'}
$stream=& $cli monitor --section cpu,memory --count 2 --interval 250 --format json | ConvertFrom-Json
if($stream.samples.Count -ne 2){throw 'Bad monitor output.'}
$lines=@(
    '{"jsonrpc":"2.0","method":"initialize","params":{"protocolVersion":"2025-06-18"},"id":1}'
    '{"jsonrpc":"2.0","method":"notifications/initialized"}'
    '{"jsonrpc":"2.0","method":"tools/list","id":2}'
    '{"jsonrpc":"2.0","method":"tools/call","params":{"name":"amber_inventory","arguments":{"sections":"cpu"}},"id":3}'
    '{"jsonrpc":"2.0","method":"tools/call","params":{"name":"stress"},"id":4}'
)
$replies=@($lines | & $cli mcp | ForEach-Object {$_ | ConvertFrom-Json})
if($replies.Count -ne 4 -or $replies[1].result.tools.Count -ne 4 -or $replies[1].result.tools.name -notcontains 'amber_summary' -or
   $replies[2].result.structuredContent.status -ne 'complete' -or $replies[3].error.code -ne -32602) {throw 'MCP failed.'}
"AmberToolbox $($meta.version) / CLI and MCP passed."
