param([Parameter(Mandatory=$true)][string]$Directory)
$ErrorActionPreference='Stop'
$folder=(Resolve-Path -LiteralPath $Directory).Path
$manifest=[IO.File]::ReadAllBytes("$folder\SHA256SUMS.txt")
$signature=[IO.File]::ReadAllBytes("$folder\SHA256SUMS.txt.sig")
$rsa=[Security.Cryptography.RSACng]::new()
try{
  $key=[Security.Cryptography.RSAParameters]::new()
  $key.Exponent=[byte[]]@(1,0,1)
  $key.Modulus=[Convert]::FromBase64String("r0RZzJimlBaYZhd6VmC5QOGn7rQBPrzoNokgTqU51EoBCgUHsEndK61uimoezy4Z/Z4m0w8MBAlaC3tzivmimOE3U4C6LH7euGZ4hTtHY8toCYF8osKF6xmavM9eL/WdnxIJH8m6hDkS33RoSJ5DRZa3Ajbff9Asi6B50wyc4cqmN5xwB3kvvYomBB7ZRHCEoHPwzf3DEDPEQmPk2m3uAFyeFnHb+3JuVqhbwQczHhRLmM6z2mNtjuSb3qqmUEOSG/UGZ1iml35/WzvKqZh0uDXR5mN9mbMO4+eBtHfcijE533ozaOcGyYEkVMFsqr/RfVpnKWDMOHSGcy3wPJinP80OBl97fvK8GqJfGmzh+oe9xqHtbpJULLXyTHjuqLfzMTzung977NOUn/TWfz23jHKT9YBzDwP8Lp2zID/FmqyM8u3UQEDts5tbeEKshW4jyEDNN7lfckB/EU9sXyEsspQv61ory4HHSFrQ8OWUIYKHRkn3eT7xvb+xfyXgCNoV")
  $rsa.ImportParameters($key)
  if(!$rsa.VerifyData($manifest,$signature,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)){throw 'Invalid release signature'}
}finally{$rsa.Dispose()}
$rows=[Text.Encoding]::ASCII.GetString($manifest).TrimEnd().Split("`n")
if($rows.Count -ne 3 -or $rows[0] -notmatch '^# Ys8-Island-Journal v[\w.-]+$'){throw 'Invalid release list'}
$rows[0]
foreach($row in $rows[1..2]){
  if($row -notmatch '^([0-9a-f]{64})  (Ys8-Island-Journal-R[0-9]+(-source)?\.zip)$'){throw 'Unexpected package'}
  $hash=$Matches[1]
  $file=$Matches[2]
  if((Get-FileHash -LiteralPath "$folder\$file" -Algorithm SHA256).Hash -ne $hash){throw "File changed: $file"}
  "Verified $file"
}
