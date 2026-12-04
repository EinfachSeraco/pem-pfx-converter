<p align="center">
  <img src="docs/images/logo.png" width="96" alt="PEM ⇄ PFX Converter logo">
</p>

<h1 align="center">PEM ⇄ PFX Converter</h1>

<p align="center">
  Convert TLS certificates between <b>PEM</b> and <b>PFX / PKCS#12</b> – as a Windows app or right in the browser.<br>
  No OpenSSL, no command line, no upload.
</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="MIT License"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078d4.svg" alt="Windows 10 | 11">
  <img src="https://img.shields.io/badge/.NET-10-512bd4.svg" alt=".NET 10">
  <img src="https://img.shields.io/badge/language-English%20%7C%20Deutsch-555.svg" alt="English | Deutsch">
</p>

<p align="center"><b>English</b> · <a href="README.de.md">Deutsch</a></p>

---

## Why?

Windows, IIS and Azure want a **PFX** file (certificate + private key + chain in one password-protected container).
nginx, Apache, HAProxy, Docker and Kubernetes want separate **PEM** files.
Converting between the two usually means looking up OpenSSL commands every time – this tool does it with a few clicks
and explains every field along the way.

## Features

- **PEM → PFX**: certificate, private key and intermediate certificates into one PFX file
  - key from a file **or pasted as text** (even just the Base64 block)
  - finds the certificate that matches the key automatically and **sorts the chain**
  - supports PKCS#8, PKCS#1 (`RSA PRIVATE KEY`), SEC1 (`EC PRIVATE KEY`) and encrypted keys
  - choice of **AES-256** (modern) or **TripleDES** (Windows Server 2016, Java 8)
- **PFX → PEM**: separate files (`.crt`, `.key`, `.chain.crt`, `.fullchain.crt`) or one combined `.pem`
  - optionally encrypts the exported key
  - opens modern and legacy PFX files (AES, 3DES, RC2)
- **RSA and ECDSA** (P-256, P-384, P-521)
- **German and English** user interface, switchable at any time
- Every field explains which format it expects, and error messages tell you what went wrong in plain language
- Works fully **offline / locally** – keys never leave your machine
- Three ways to use it: **Windows app**, **installer**, **web page** (single HTML file)

## Screenshots

| PEM → PFX | PFX → PEM |
|---|---|
| ![PEM to PFX](docs/images/app-pem2pfx-en.png) | ![PFX to PEM](docs/images/app-pfx2pem-en.png) |

<details>
<summary><b>More screenshots</b> – pasted key, installer, web version</summary>

**Private key pasted as text**

![Key as text](docs/images/app-pem2pfx-text-en.png)

**Installer**

![Setup](docs/images/setup-en.png)

**Web version**

| Input | Result |
|---|---|
| ![Web PEM to PFX](docs/images/web-pem2pfx-en.jpg) | ![Web PFX to PEM](docs/images/web-pfx2pem-en.jpg) |

</details>

## Installation

### Option 1 – Installer (recommended)

1. Download **`PEM-PFX-Converter-Setup.exe`** from the [Releases](../../releases) page.
2. Run it. It installs **for your user only** – no administrator rights and no separate .NET runtime needed.
3. Start the converter from the Start menu.

> **Note:** the installer is not code-signed yet, so Windows SmartScreen may show
> *“Windows protected your PC”*. Click **More info → Run anyway**.

Uninstall via **Settings › Apps › Installed apps**. Only the files the installer created are removed.

Silent installation for software deployment:

```powershell
PEM-PFX-Converter-Setup.exe /S                        # silent, default folder
PEM-PFX-Converter-Setup.exe /S /DIR="D:\Tools\PEMPFX" # silent, custom folder
PEM-PFX-Converter-Setup.exe /LANG=en                  # force the installer language (de|en)
```

### Option 2 – Web version

Open [`Web/index.html`](Web/index.html) in a browser, or upload that single file to any web server.
Everything runs in the visitor's browser – nothing is uploaded. EC keys need the Web Crypto API, which browsers
only provide on **HTTPS** pages (and on `localhost`).

### Option 3 – Build it yourself

See [Building from source](#building-from-source).

## Usage

### PEM → PFX (e.g. for Windows / IIS / Azure)

1. **Certificate** – your certificate file (`.crt`, `.pem`, `.cer`; PEM or DER).
2. **Private key** – the `.key` file you created together with the certificate request,
   or switch to **Paste as text** and paste it. Leave it empty if the key is already inside the certificate file.
3. **Key password** – only if the key starts with `-----BEGIN ENCRYPTED PRIVATE KEY-----`.
4. **Intermediate certificates** – the CA bundle from your certificate provider (`chain.crt`, `ca-bundle.crt`).
5. Set a **PFX password**, choose the **encryption** (AES-256 unless the target system is old), and click **Convert to PFX**.

### PFX → PEM (e.g. for nginx / Apache / HAProxy)

1. Select the **PFX file** and enter its password.
2. Choose the output folder and a base file name.
3. Choose **Separate files** or **One combined file**, and click **Convert to PEM**.

| File | Content | Typical use |
|---|---|---|
| `name.crt` | server certificate | |
| `name.key` | private key (PKCS#8) | nginx `ssl_certificate_key`, Apache `SSLCertificateKeyFile` |
| `name.chain.crt` | intermediate certificates only | |
| `name.fullchain.crt` | certificate + intermediates | nginx `ssl_certificate`, Apache `SSLCertificateFile` |
| `name.pem` (combined) | key + certificate + chain | HAProxy |

## Which format does my system need?

| System | Format |
|---|---|
| Windows, IIS, Exchange, RDP, Azure App Service / Key Vault | PFX |
| Java (Tomcat, keystores) | PKCS#12 (= PFX) |
| nginx, Apache | PEM: fullchain + key |
| HAProxy | PEM: one combined file |
| Docker / Kubernetes TLS secrets | PEM: `tls.crt` (fullchain) + `tls.key` |

## Troubleshooting

| Problem | Cause / solution |
|---|---|
| “The private key does not match any of the certificates” | Wrong key – use the key that was created together with the certificate request (CSR). |
| Windows Server 2016 rejects the PFX password | The PFX uses AES-256. Create it again with **TripleDES** encryption. |
| Key contains `Proc-Type: 4,ENCRYPTED` | Legacy OpenSSL encryption. Convert first: `openssl pkcs8 -topk8 -in old.key -out new.key` |
| Browser warns about an incomplete chain | The server only sends the certificate. Use `fullchain.crt`, or include the intermediates in the PFX. |
| nginx asks for a password on start | The key is encrypted. Export it again and leave **Encrypt key** empty. |

## Building from source

Requirements: Windows 10/11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/EinfachSeraco/pem-pfx-converter.git
cd pem-pfx-converter

dotnet run --project PemPfxConverter      # start the app
dotnet test                               # run the tests
powershell -ExecutionPolicy Bypass -File build.ps1   # build dist\PEM-PFX-Converter-Setup.exe
```

`build.ps1` publishes the app self-contained (with the .NET runtime), zips it, builds a small `uninstall.exe`,
and embeds both into the setup.

### Project structure

```
PemPfxConverter/      Windows app (WinForms, .NET 10)
  Converter.cs          all conversion logic, no UI
  MainForm.cs           user interface
  Lang.cs               German/English texts
Installer/            setup.exe and uninstall.exe (.NET Framework 4.8, included in Windows)
Web/index.html        complete web version (node-forge + Web Crypto API)
Tests/                xUnit tests – generate their own test PKI, no external files needed
Tools/IconGen         draws the app icon in all sizes
Tools/DevServer       small local web server for testing the web version
Tools/Shots           renders the screenshots in docs/images
build.ps1             builds app + installer
```

## Security & privacy

- All processing happens locally – in the Windows app or in the visitor's browser. Nothing is sent anywhere.
- Keys from PFX files are loaded as ephemeral keys, so Windows does not write key files to disk.
- The tool asks before creating a PFX without a password and before overwriting files.
- The web version loads node-forge from cdnjs with a Subresource Integrity hash; you can also host the library yourself.

## License

[MIT](LICENSE) © Einfach_Seraco

The web version uses [node-forge](https://github.com/digitalbazaar/forge) (BSD-3-Clause / GPL-2.0 dual license).
