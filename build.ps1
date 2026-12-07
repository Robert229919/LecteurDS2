# Fabrique dist\LecteurDS2.exe avec le compilateur C# fourni avec Windows (rien à installer).
$ErrorActionPreference = 'Stop'
$ici = $PSScriptRoot
$dist = Join-Path $ici 'dist'
$deps = Join-Path $ici '.deps'
New-Item -ItemType Directory -Force $dist, $deps | Out-Null

# Composant Microsoft WebView2 (paquet NuGet officiel, version et empreinte figées).
$wv = '1.0.4370.26'
$empreinte = '1C0DACAC84B70109B3FD42F90C53A0BA942ABC3A87590D7A4E0CCD86E4A06CF4'
$paquet = Join-Path $deps "webview2-$wv.zip"
if (-not (Test-Path $paquet)) {
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -UseBasicParsing "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$wv/microsoft.web.webview2.$wv.nupkg" -OutFile $paquet
}
if ((Get-FileHash $paquet -Algorithm SHA256).Hash -ne $empreinte) { throw "Empreinte inattendue pour $paquet." }
$sdk = Join-Path $deps "webview2-$wv"
if (-not (Test-Path $sdk)) { Expand-Archive $paquet $sdk }
$core = "$sdk\lib\net462\Microsoft.Web.WebView2.Core.dll"
$winforms = "$sdk\lib\net462\Microsoft.Web.WebView2.WinForms.dll"
$chargeur = "$sdk\runtimes\win-x64\native\WebView2Loader.dll"

# Le décodeur (dss-codec 0.1.8, MIT) est intégré dans la page.
$licence = Get-Content "$ici\vendor\LICENSE" -Raw
$js = (Get-Content "$ici\vendor\dss_codec_wasm.js" -Raw) `
    -replace '(?m)^export \{[^}]*\};\s*$', '' `
    -replace '(?m)^export ', '' `
    -replace 'import\.meta\.url', 'location.href'
$wasm = [Convert]::ToBase64String([IO.File]::ReadAllBytes("$ici\vendor\dss_codec_wasm_bg.wasm"))
$page = [IO.File]::ReadAllText("$ici\src\lecteur.html", [Text.Encoding]::UTF8).
    Replace('/*__DECODEUR__*/', "/*`ndss-codec 0.1.8`n$licence*/`n$js").
    Replace('/*__WASM__*/', $wasm)
$html = Join-Path $dist 'lecteur.html'
[IO.File]::WriteAllText($html, $page, (New-Object Text.UTF8Encoding $false))

$version = (Get-Content "$ici\VERSION" -Raw).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "VERSION doit être de la forme 1.2.3 (lu : $version)." }
$infos = Join-Path $dist 'Version.cs'
@"
[assembly: System.Reflection.AssemblyTitle("Lecteur DS2")]
[assembly: System.Reflection.AssemblyProduct("Lecteur DS2")]
[assembly: System.Reflection.AssemblyVersion("$version.0")]
[assembly: System.Reflection.AssemblyFileVersion("$version.0")]
"@ | Set-Content $infos -Encoding utf8

$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$dist\LecteurDS2.exe" `
    "/win32icon:$ici\src\icone.ico" "/win32manifest:$ici\src\app.manifest" `
    "/resource:$html,lecteur.html" `
    "/resource:$core,Microsoft.Web.WebView2.Core.dll" `
    "/resource:$winforms,Microsoft.Web.WebView2.WinForms.dll" `
    "/resource:$chargeur,WebView2Loader.dll" `
    "/reference:$core" "/reference:$winforms" `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll `
    $infos "$ici\src\Programme.cs" "$ici\src\Fenetre.cs" "$ici\src\MiniFenetre.cs" "$ici\src\Pedales.cs" "$ici\src\Fleches.cs" "$ici\src\Explorateur.cs" "$ici\src\ChoixDossier.cs" "$ici\src\MiseAJour.cs"
if ($LASTEXITCODE) { throw "La compilation a échoué ($LASTEXITCODE)." }
Get-Item "$dist\LecteurDS2.exe" | Select-Object FullName, Length
