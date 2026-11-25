$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\backend\NexusOms.WmsRma.Api'
$tempDirectory = Join-Path ([IO.Path]::GetTempPath()) ('wms-smoke-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDirectory | Out-Null
$oldConnection = $env:ConnectionStrings__WmsDb
$env:ConnectionStrings__WmsDb = 'Data Source=' + (Join-Path $tempDirectory 'test.db')
$base = 'http://localhost:5198/api/wms'
function Post($path, $body) { Invoke-RestMethod -Uri ($base + $path) -Method Post -ContentType 'application/json' -Body ($body | ConvertTo-Json) }
function Check($condition, $message) { if (-not $condition) { throw $message } }
try {
    $apiProcess = Start-Process dotnet -ArgumentList 'bin/Debug/net8.0/NexusOms.WmsRma.Api.dll --urls http://localhost:5198' -WorkingDirectory $project -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $tempDirectory 'api.log') -RedirectStandardError (Join-Path $tempDirectory 'api-error.log')
    $ready = $false
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        try { $before = Invoke-RestMethod ($base + '/inventory'); $ready = $true; break } catch { Start-Sleep -Milliseconds 500 }
    }
    Check $ready 'API did not start; inspect logs in the temporary directory.'
    $stock = $before | Where-Object sku -eq 'NXS-CBL-008'
    $proposal = Post '/replenishments' @{ sku = $stock.sku; quantity = 7 }
    Post "/replenishments/$($proposal.id)/submit" @{} | Out-Null
    Post "/replenishments/$($proposal.id)/submit" @{} | Out-Null
    $orders = Invoke-RestMethod ($base + '/work-orders')
    $proposals = Invoke-RestMethod ($base + '/replenishments')
    $linked = $proposals | Where-Object id -eq $proposal.id
    $receipt = $orders | Where-Object id -eq $linked.receiptWorkOrderId
    Check ($null -ne $receipt) 'Linked receipt missing.'
    Check (@($orders | Where-Object reference -eq $receipt.reference).Count -eq 1) 'Duplicate receipt created.'
    Post "/work-orders/$($receipt.id)/transition" @{ status = 'QcPending' } | Out-Null
    Post "/work-orders/$($receipt.id)/scan" @{ code = 'SMOKE-BARCODE' } | Out-Null
    Post "/work-orders/$($receipt.id)/transition" @{ status = 'ReadyToPutAway' } | Out-Null
    Post "/work-orders/$($receipt.id)/transition" @{ status = 'ReadyToPutAway' } | Out-Null
    $afterRows = Invoke-RestMethod ($base + '/inventory')
    $after = $afterRows | Where-Object sku -eq $stock.sku
    Check ($after.onHand -eq ($stock.onHand + 7)) "Stock was not incremented exactly once. Before=$($stock.onHand), after=$($after.onHand), expected=$($stock.onHand + 7). Logs: $tempDirectory"
    $finalProposals = Invoke-RestMethod ($base + '/replenishments')
    $closed = $finalProposals | Where-Object id -eq $proposal.id
    Check ($closed.status -eq 'Closed') 'Proposal did not close.'
    $ledger = Invoke-RestMethod ($base + '/stock-movements')
    Check (@($ledger | Where-Object reference -eq $receipt.code).Count -eq 1) 'Expected one persisted ledger entry.'
    Write-Output "PASS: HTTP proposal -> linked receipt -> QC -> scan -> stock +7 -> Closed; duplicate calls safe. Logs: $tempDirectory"
} finally {
    if ($apiProcess -and -not $apiProcess.HasExited) { Stop-Process -Id $apiProcess.Id }
    $env:ConnectionStrings__WmsDb = $oldConnection
}
