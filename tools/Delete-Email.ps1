param(
    [Parameter(Mandatory)][string]$EmailId,
    [Parameter(Mandatory)][string]$EmailAddress,
    [Parameter(Mandatory)][string]$EmailService
)

if ($EmailService -notin @('gmail', 'outlook')) {
    Write-Host "invalid email service. valid options are: gmail, outlook."
    exit 1
}

write-host "email id: $EmailId"
write-host "email address: $EmailAddress"
write-host "email service: $EmailService"

$uri = "http://fairladyz.local:5005/api/v1/emails/$($EmailId)?service=$($EmailService)&userEmail=$($EmailAddress)   "

Write-Host "delete URI: $uri"

try {
    Invoke-RestMethod -Method Delete -Uri $uri | Out-Null
    Write-Host "email deleted successfully"
}
catch {
    $message = $_.ErrorDetails.Message
    if (-not $message) { $message = $_.Exception.Message }
    Write-Host "error deleting email: $message"
    exit 1
}
