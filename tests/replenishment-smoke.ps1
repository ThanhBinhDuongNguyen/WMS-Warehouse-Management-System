param([string]$ApiDll = (Join-Path $PSScriptRoot '..\backend\NexusOms.WmsRma.Api\bin\Debug\net10.0\NexusOms.WmsRma.Api.dll'))

$ErrorActionPreference = 'Stop'
$dll = (Resolve-Path -LiteralPath $ApiDll).Path
$tempDirectory = Join-Path ([IO.Path]::GetTempPath()) ('wms-smoke-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDirectory | Out-Null
$origin = 'http://127.0.0.1:5198'
$base = $origin + '/api/wms'
$environment = @{
    ASPNETCORE_ENVIRONMENT = 'Development'
    DOTNET_ENVIRONMENT = 'Development'
    ConnectionStrings__WmsDb = 'Data Source=' + (Join-Path $tempDirectory 'test.db')
    WmsSecurity__DataProtectionPath = Join-Path $tempDirectory 'keys'
}
function GetWarehouse($path) { Invoke-RestMethod -Uri ($base + $path) -WebSession $session }
function Post($path, $body) {
    Invoke-RestMethod -Uri ($base + $path) -Method Post -ContentType 'application/json' -Body ($body | ConvertTo-Json) -WebSession $session -Headers @{ 'X-CSRF-TOKEN' = $csrf }
}
function Check($condition, $message) { if (-not $condition) { throw $message } }
try {
    $apiProcess = Start-Process dotnet -ArgumentList ('"{0}" --urls {1}' -f $dll,$origin) -WorkingDirectory (Split-Path $dll) -Environment $environment -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $tempDirectory 'api.log') -RedirectStandardError (Join-Path $tempDirectory 'api-error.log')
    $ready = $false
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        try { Invoke-RestMethod ($origin + '/health') | Out-Null; $ready = $true; break } catch { Start-Sleep -Milliseconds 500 }
    }
    Check $ready 'API did not start; inspect logs in the temporary directory.'
    $csrf = (Invoke-RestMethod ($base + '/auth/csrf') -SessionVariable session).requestToken
    Post '/auth/login' @{ username = 'supervisor'; password = 'WmsDemo!2026' } | Out-Null
    $csrf = (GetWarehouse '/auth/csrf').requestToken
    $before = GetWarehouse '/inventory'
    $stock = $before | Where-Object sku -eq 'NXS-CBL-008'
    $proposal = Post '/replenishments' @{ sku = $stock.sku; location = $stock.location; quantity = 7 }
    Post "/replenishments/$($proposal.id)/submit" @{} | Out-Null
    Post "/replenishments/$($proposal.id)/submit" @{} | Out-Null
    $orders = GetWarehouse '/work-orders'
    $proposals = GetWarehouse '/replenishments'
    $linked = $proposals | Where-Object id -eq $proposal.id
    $receipt = $orders | Where-Object id -eq $linked.receiptWorkOrderId
    Check ($null -ne $receipt) 'Linked receipt missing.'
    Check (@($orders | Where-Object reference -eq $receipt.reference).Count -eq 1) 'Duplicate receipt created.'
    Post "/work-orders/$($receipt.id)/transition" @{ status = 'QcPending' } | Out-Null
    Post "/work-orders/$($receipt.id)/scan" @{ code = $stock.sku } | Out-Null
    Post "/work-orders/$($receipt.id)/transition" @{ status = 'ReadyToPutAway' } | Out-Null
    Post "/work-orders/$($receipt.id)/transition" @{ status = 'PutAway' } | Out-Null
    Post "/work-orders/$($receipt.id)/transition" @{ status = 'PutAway' } | Out-Null
    $afterRows = GetWarehouse '/inventory'
    $after = $afterRows | Where-Object sku -eq $stock.sku
    Check ($after.onHand -eq ($stock.onHand + 7)) "Stock was not incremented exactly once. Before=$($stock.onHand), after=$($after.onHand), expected=$($stock.onHand + 7). Logs: $tempDirectory"
    $finalProposals = GetWarehouse '/replenishments'
    $closed = $finalProposals | Where-Object id -eq $proposal.id
    Check ($closed.status -eq 'Closed') 'Proposal did not close.'
    $ledger = GetWarehouse '/stock-movements'
    Check (@($ledger | Where-Object reference -eq $receipt.code).Count -eq 1) 'Expected one persisted ledger entry.'
    Write-Output "PASS: HTTP proposal -> linked receipt -> QC -> scan -> stock +7 -> Closed; duplicate calls safe. Logs: $tempDirectory"
} finally {
    if ($apiProcess -and -not $apiProcess.HasExited) { Stop-Process -Id $apiProcess.Id }
}
