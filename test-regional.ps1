# Run under Windows PowerShell 5.1 after build-regional.ps1. Live requests use a public sample game.
param([string]$Playnite = "$HOME\AppData\Local\Playnite", [switch]$Live)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop' -or [Environment]::Is64BitProcess) {
    $args32 = @('-NoProfile','-STA','-ExecutionPolicy','Bypass','-File',$PSCommandPath,'-Playnite',$Playnite)
    if ($Live) { $args32 += '-Live' }
    & "$env:windir\SysWOW64\WindowsPowerShell\v1.0\powershell.exe" @args32
    if ($LASTEXITCODE) { throw 'Regional price test failed' }
    return
}
[Reflection.Assembly]::LoadFrom("$Playnite\Playnite.SDK.dll") | Out-Null
[Reflection.Assembly]::LoadFrom("$Playnite\AngleSharp.dll") | Out-Null
[Reflection.Assembly]::LoadFrom("$PSScriptRoot\source\bin\Release\IsThereAnyDeal.dll") | Out-Null
function New-Market([string]$country, [string]$currency) {
    $m = New-Object IsThereAnyDeal.Models.ApiWebsite.Country
    $m.Alpha2=$country
    $m.Currency=$currency
    $m.Name=$country
    return $m
}
$co=New-Market CO COP
$ua=New-Market UA UAH
$de=New-Market DE EUR
[IsThereAnyDeal.Views.RegionalPricesView]::new() | Out-Null
$offer = New-Object IsThereAnyDeal.Services.RegionalOffer
$offer.Price = New-Object 'IsThereAnyDeal.Services.RegionalOffer+Amount'
$offer.Price.Value = 12345
$offer.Price.Currency = 'COP'
$offer.Url = 'https://store.steampowered.com.example.com/'
$quote = [IsThereAnyDeal.Services.StorePrice]::new('Steam',$co,$offer,$null,'Steam','Missing')
if ($null -ne $quote.Usd -or $quote.HasLink -or $quote.Local -ne 'COP 12,345.00') { throw 'Unconverted amount or untrusted link displayed incorrectly' }
$offer.Price.Currency = 'USD'
$offer.Price.Value = 9.75
$offer.Url = 'https://store.steampowered.com/app/1091500/'
$quote = [IsThereAnyDeal.Services.StorePrice]::new('Steam',$co,$offer,$null,'Steam','Missing')
if ($quote.Usd -ne 9.75 -or !$quote.HasLink) { throw 'USD or official link failed' }
'WPF view, network failure display, USD and link tests passed.'
if (!$Live) { return }
$ct=[Threading.CancellationToken]::None
$all=[IsThereAnyDeal.Services.IsThereAnyDealApi]::SearchRegional('Cyberpunk 2077',$ct).GetAwaiter().GetResult()
$game=$all | Where-Object Title -eq 'Cyberpunk 2077' | Select-Object -First 1
if (!$game) { throw 'Test title not returned by IsThereAnyDeal' }
$data=[IsThereAnyDeal.Services.PriceComparison]::LoadAsync($game,$co,$ua,$de,$ct).GetAwaiter().GetResult()
if (!$data.Rates) { throw 'No current daily rates available' }
$data.Rows | Format-Table Store,Market,Local,Converted,Source,Best
foreach ($code in 'COP','UAH','EUR') {
    $row=$data.Rows|Where-Object { $_.Local -like "$code *" }|Select-Object -First 1
    if (!$row) { throw "No $code offer for the live sample. Check catalog availability." }
    $amount=[decimal]::Parse($row.Local.Substring(4),[Globalization.CultureInfo]::InvariantCulture)
    if ([Math]::Abs($data.Rates.ToUsd($amount,$code) - $row.Usd) -gt 0.01) { throw 'Conversion discrepancy' }
}
if (!$data.Rows[0].Best) { throw 'Lowest price not highlighted' }
'Three currencies checked against one snapshot.'
