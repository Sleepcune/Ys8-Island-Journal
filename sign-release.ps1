param(
 [Parameter(Mandatory=$true)][string]$Directory,
 [Parameter(Mandatory=$true)][ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+(-rc\.[0-9]+)?$')][string]$Tag,
 [Parameter(Mandatory=$true)][ValidateRange(1,999999)][int]$Revision
)
$ErrorActionPreference='Stop'
$folder=(Resolve-Path -LiteralPath $Directory).Path
$rows=@("# Ys8-Island-Journal $Tag")
foreach($file in @("Ys8-Island-Journal-R$Revision.zip","Ys8-Island-Journal-R$Revision-source.zip")){
 $rows+=(Get-FileHash -LiteralPath "$folder\$file" -Algorithm SHA256).Hash.ToLowerInvariant()+"  "+$file
}
$manifest="$folder\SHA256SUMS.txt"
$keyName='Sleepcune.Ys8-Island-Journal.Release.1'
$key=[Security.Cryptography.CngKey]::Open($keyName)
try{
 $rsa=[Security.Cryptography.RSACng]::new($key)
 try{
  $public=[Convert]::ToBase64String($rsa.ExportParameters($false).Modulus)
  if(![IO.File]::ReadAllText("$PSScriptRoot\verify-release.ps1").Contains($public)){throw 'Unexpected signing key'}
  $bytes=[Text.Encoding]::ASCII.GetBytes(($rows -join "`n")+"`n")
  $signature=$rsa.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
  [IO.File]::WriteAllBytes($manifest,$bytes)
  [IO.File]::WriteAllBytes($manifest+".sig",$signature)
 }finally{$rsa.Dispose()}
}finally{$key.Dispose()}
& "$PSScriptRoot\verify-release.ps1" -Directory $folder
