<#
.SYNOPSIS
  Simulates an external source: signs a payload with the source secret (HMAC-SHA256) and posts it to the Agent.

.EXAMPLE
  .\tools\send-event.ps1                      # sensor alarm (default)
  .\tools\send-event.ps1 -Kind manual         # manual report
  .\tools\send-event.ps1 -Kind sensor -BadSignature   # expect 401
#>
param(
    [ValidateSet('sensor', 'manual')]
    [string]$Kind = 'sensor',
    [string]$AgentUrl = 'https://localhost:7101',
    [switch]$BadSignature
)

$ErrorActionPreference = 'Stop'

if ($Kind -eq 'sensor') {
    $sourceId = 'sensor-north'
    $secret   = 'DEV-ONLY-sensor-north-secret'
    $payload  = [ordered]@{
        alarmId     = "A-$(Get-Random -Maximum 99999)"
        sensorId    = 'S-17'
        measurement = 'Pressure'
        value       = 9.4
        threshold   = 7.5
        unit        = 'bar'
        site        = 'Pump station 3'
        lat         = 32.08
        lng         = 34.78
        timestamp   = (Get-Date).ToUniversalTime().ToString('o')
    }
} else {
    $sourceId = 'manual-portal'
    $secret   = 'DEV-ONLY-manual-portal-secret'
    $payload  = [ordered]@{
        externalId  = "M-$(Get-Random -Maximum 99999)"
        title       = 'Water leak reported by resident'
        description = 'Water flowing from the main pipe near the entrance'
        location    = 'Herzl St 10, Tel Aviv'
        priority    = 'Medium'
    }
}

$body      = $payload | ConvertTo-Json -Compress
$bodyBytes = [System.Text.Encoding]::UTF8.GetBytes($body)
$timestamp = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds().ToString()

# signature = hex(HMAC-SHA256(secret, "{timestamp}.{body}"))
$hmac = [System.Security.Cryptography.HMACSHA256]::new([System.Text.Encoding]::UTF8.GetBytes($secret))
$toSign = [byte[]]([System.Text.Encoding]::UTF8.GetBytes("$timestamp.") + $bodyBytes)
$signature = 'sha256=' + (($hmac.ComputeHash($toSign) | ForEach-Object { $_.ToString('x2') }) -join '')
if ($BadSignature) { $signature = 'sha256=' + ('0' * 64) }

Write-Host "POST $AgentUrl/ingest/$sourceId" -ForegroundColor Cyan
Write-Host $body

try {
    $response = Invoke-WebRequest -Method Post -Uri "$AgentUrl/ingest/$sourceId" `
        -ContentType 'application/json; charset=utf-8' -Body $bodyBytes -UseBasicParsing `
        -Headers @{ 'X-Source-Timestamp' = $timestamp; 'X-Source-Signature' = $signature }
    Write-Host "$($response.StatusCode) $($response.Content)" -ForegroundColor Green
} catch {
    $status = $_.Exception.Response.StatusCode.value__
    Write-Host "Request failed: HTTP $status" -ForegroundColor Red
}
