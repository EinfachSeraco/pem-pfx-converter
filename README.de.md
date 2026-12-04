<p align="center">
  <img src="docs/images/logo.png" width="96" alt="Logo PEM ⇄ PFX Konverter">
</p>

<h1 align="center">PEM ⇄ PFX Konverter</h1>

<p align="center">
  TLS-Zertifikate zwischen <b>PEM</b> und <b>PFX / PKCS#12</b> umwandeln – als Windows-App oder direkt im Browser.<br>
  Ohne OpenSSL, ohne Kommandozeile, ohne Upload.
</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/Lizenz-MIT-blue.svg" alt="MIT-Lizenz"></a>
  <img src="https://img.shields.io/badge/Plattform-Windows%2010%20%7C%2011-0078d4.svg" alt="Windows 10 | 11">
  <img src="https://img.shields.io/badge/.NET-10-512bd4.svg" alt=".NET 10">
  <img src="https://img.shields.io/badge/Sprache-Deutsch%20%7C%20English-555.svg" alt="Deutsch | English">
</p>

<p align="center"><a href="README.md">English</a> · <b>Deutsch</b></p>

---

## Wozu?

Windows, IIS und Azure wollen eine **PFX**-Datei (Zertifikat + privater Schlüssel + Kette in einem passwortgeschützten Container).
nginx, Apache, HAProxy, Docker und Kubernetes wollen getrennte **PEM**-Dateien.
Die Umwandlung heißt normalerweise: jedes Mal OpenSSL-Befehle nachschlagen. Dieses Werkzeug erledigt das mit ein paar Klicks
und erklärt dabei jedes Feld.

## Funktionen

- **PEM → PFX**: Zertifikat, privater Schlüssel und Zwischenzertifikate in eine PFX-Datei
  - Schlüssel aus Datei **oder als Text eingefügt** (auch nur der Base64-Block)
  - findet automatisch das zum Schlüssel passende Zertifikat und **sortiert die Kette**
  - unterstützt PKCS#8, PKCS#1 (`RSA PRIVATE KEY`), SEC1 (`EC PRIVATE KEY`) und verschlüsselte Schlüssel
  - Wahl zwischen **AES-256** (modern) und **TripleDES** (Windows Server 2016, Java 8)
- **PFX → PEM**: getrennte Dateien (`.crt`, `.key`, `.chain.crt`, `.fullchain.crt`) oder eine kombinierte `.pem`
  - exportierter Schlüssel optional verschlüsselt
  - öffnet moderne und alte PFX-Dateien (AES, 3DES, RC2)
- **RSA und ECDSA** (P-256, P-384, P-521)
- Oberfläche **Deutsch und Englisch**, jederzeit umschaltbar
- Jedes Feld erklärt sein erwartetes Format; Fehlermeldungen sagen verständlich, was nicht stimmt
- Läuft komplett **lokal** – Schlüssel verlassen nie den Rechner
- Drei Varianten: **Windows-App**, **Installer**, **Webseite** (eine einzelne HTML-Datei)

## Screenshots

| PEM → PFX | PFX → PEM |
|---|---|
| ![PEM nach PFX](docs/images/app-pem2pfx-de.png) | ![PFX nach PEM](docs/images/app-pfx2pem-de.png) |

<details>
<summary><b>Weitere Screenshots</b> – Schlüssel als Text, Installer, Webversion</summary>

**Privater Schlüssel als Text eingefügt**

![Schlüssel als Text](docs/images/app-pem2pfx-text-de.png)

**Installer**

![Setup](docs/images/setup-de.png)

**Webversion**

![Webversion](docs/images/web-pem2pfx-de.jpg)

</details>

## Installation

### Variante 1 – Installer (empfohlen)

1. **`PEM-PFX-Converter-Setup.exe`** von der Seite [Releases](../../releases) herunterladen.
2. Ausführen. Installiert wird **nur für den eigenen Benutzer** – ohne Administratorrechte und ohne separate .NET-Laufzeit.
3. Den Konverter über das Startmenü starten.

> **Hinweis:** Der Installer ist noch nicht digital signiert. Windows SmartScreen zeigt daher eventuell
> *„Der Computer wurde durch Windows geschützt“*. Über **Weitere Informationen → Trotzdem ausführen** geht es weiter.

Deinstallation über **Einstellungen › Apps › Installierte Apps**. Entfernt werden nur die Dateien, die der Installer angelegt hat.

Stille Installation für die Softwareverteilung:

```powershell
PEM-PFX-Converter-Setup.exe /S                        # still, Standardordner
PEM-PFX-Converter-Setup.exe /S /DIR="D:\Tools\PEMPFX" # still, eigener Ordner
PEM-PFX-Converter-Setup.exe /LANG=de                  # Sprache des Installers erzwingen (de|en)
```

### Variante 2 – Webversion

[`Web/index.html`](Web/index.html) im Browser öffnen oder diese eine Datei auf einen beliebigen Webserver hochladen.
Alles läuft im Browser des Besuchers – nichts wird hochgeladen. EC-Schlüssel benötigen die Web Crypto API, die Browser
nur auf **HTTPS**-Seiten (und auf `localhost`) bereitstellen.

### Variante 3 – Selbst bauen

Siehe [Aus dem Quellcode bauen](#aus-dem-quellcode-bauen).

## Bedienung

### PEM → PFX (z. B. für Windows / IIS / Azure)

1. **Zertifikat** – die Zertifikatsdatei (`.crt`, `.pem`, `.cer`; PEM oder DER).
2. **Privater Schlüssel** – die `.key`-Datei, die zusammen mit der Zertifikatsanforderung entstanden ist,
   oder auf **Als Text einfügen** umschalten und einfügen. Leer lassen, wenn der Schlüssel schon in der Zertifikatsdatei steckt.
3. **Schlüssel-Passwort** – nur wenn der Schlüssel mit `-----BEGIN ENCRYPTED PRIVATE KEY-----` beginnt.
4. **Zwischenzertifikate** – das CA-Bundle des Zertifikatsanbieters (`chain.crt`, `ca-bundle.crt`).
5. **PFX-Passwort** vergeben, **Verschlüsselung** wählen (AES-256, außer das Zielsystem ist alt) und **In PFX umwandeln** klicken.

### PFX → PEM (z. B. für nginx / Apache / HAProxy)

1. **PFX-Datei** auswählen und ihr Passwort eingeben.
2. Ausgabeordner und Dateinamen festlegen.
3. **Getrennte Dateien** oder **Eine kombinierte Datei** wählen und **In PEM umwandeln** klicken.

| Datei | Inhalt | Typische Verwendung |
|---|---|---|
| `name.crt` | Server-Zertifikat | |
| `name.key` | privater Schlüssel (PKCS#8) | nginx `ssl_certificate_key`, Apache `SSLCertificateKeyFile` |
| `name.chain.crt` | nur Zwischenzertifikate | |
| `name.fullchain.crt` | Zertifikat + Zwischenzertifikate | nginx `ssl_certificate`, Apache `SSLCertificateFile` |
| `name.pem` (kombiniert) | Schlüssel + Zertifikat + Kette | HAProxy |

## Welches Format braucht mein System?

| System | Format |
|---|---|
| Windows, IIS, Exchange, RDP, Azure App Service / Key Vault | PFX |
| Java (Tomcat, Keystores) | PKCS#12 (= PFX) |
| nginx, Apache | PEM: fullchain + key |
| HAProxy | PEM: eine kombinierte Datei |
| Docker / Kubernetes TLS-Secrets | PEM: `tls.crt` (fullchain) + `tls.key` |

## Fehlerbehebung

| Problem | Ursache / Lösung |
|---|---|
| „Der private Schlüssel passt zu keinem der Zertifikate“ | Falscher Schlüssel – den Schlüssel verwenden, der zusammen mit der Zertifikatsanforderung (CSR) erzeugt wurde. |
| Windows Server 2016 lehnt das PFX-Passwort ab | Die PFX ist mit AES-256 verschlüsselt. Neu erstellen mit Verschlüsselung **TripleDES**. |
| Schlüssel enthält `Proc-Type: 4,ENCRYPTED` | Alte OpenSSL-Verschlüsselung. Vorher umwandeln: `openssl pkcs8 -topk8 -in alt.key -out neu.key` |
| Browser meldet eine unvollständige Kette | Der Server liefert nur das Zertifikat aus. `fullchain.crt` verwenden bzw. Zwischenzertifikate in die PFX aufnehmen. |
| nginx fragt beim Start nach einem Passwort | Der Schlüssel ist verschlüsselt. Erneut exportieren und **Schlüssel verschlüsseln** leer lassen. |

## Aus dem Quellcode bauen

Voraussetzungen: Windows 10/11 und das [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/EinfachSeraco/pem-pfx-converter.git
cd pem-pfx-converter

dotnet run --project PemPfxConverter      # App starten
dotnet test                               # Tests ausführen
powershell -ExecutionPolicy Bypass -File build.ps1   # erzeugt dist\PEM-PFX-Converter-Setup.exe
```

`build.ps1` veröffentlicht die App eigenständig (mit .NET-Laufzeit), packt sie als ZIP, baut ein kleines `uninstall.exe`
und bettet beides in das Setup ein.

Die Projektstruktur ist in der [englischen README](README.md#project-structure) beschrieben.

## Sicherheit & Datenschutz

- Die gesamte Verarbeitung läuft lokal – in der Windows-App bzw. im Browser des Besuchers. Es wird nichts übertragen.
- Schlüssel aus PFX-Dateien werden als flüchtige Schlüssel geladen; Windows legt keine Schlüsseldateien auf der Festplatte ab.
- Das Werkzeug fragt nach, bevor es eine PFX ohne Passwort erstellt oder Dateien überschreibt.
- Die Webversion lädt node-forge von cdnjs mit einer Subresource-Integrity-Prüfsumme; die Bibliothek kann auch selbst gehostet werden.

## Lizenz

[MIT](LICENSE) © Einfach_Seraco

Die Webversion nutzt [node-forge](https://github.com/digitalbazaar/forge) (Doppellizenz BSD-3-Clause / GPL-2.0).
