using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using static PemPfxConverter.Lang;

namespace PemPfxConverter;

/// <summary>An error with a message meant for the user.</summary>
public sealed class UserException(string message) : Exception(message);

public enum PfxEncryption
{
    /// <summary>PBES2 / AES-256-CBC / SHA-256 (OpenSSL 3, Windows 10 1709+).</summary>
    Aes256,
    /// <summary>TripleDES / SHA-1 (older systems, Java 8, Windows Server 2016).</summary>
    TripleDes,
}

public sealed record ConversionResult(X509Certificate2 Leaf, bool HasPrivateKey, int ChainCount, IReadOnlyList<string> Files);

public static class Converter
{
    // ------------------------------------------------------------------ PEM -> PFX

    public static ConversionResult PemToPfx(
        string certPath,
        string? keyPath,
        string? keyText,
        string? keyPassword,
        string? chainPath,
        string pfxPath,
        string pfxPassword,
        PfxEncryption encryption)
    {
        var certs = LoadCertificates(certPath);
        if (!string.IsNullOrWhiteSpace(chainPath))
            certs.AddRange(LoadCertificates(chainPath));
        certs = certs.DistinctBy(c => c.Thumbprint).ToList();

        if (certs.Count == 0)
            throw new UserException(T(
                "In der Zertifikatsdatei wurde kein Zertifikat gefunden (erwartet: -----BEGIN CERTIFICATE-----).",
                "No certificate was found in the certificate file (expected: -----BEGIN CERTIFICATE-----)."));

        using var key = ResolveKey(certPath, keyPath, keyText, keyPassword);

        X509Certificate2? leaf = null;
        foreach (var cert in certs)
        {
            leaf = TryAttachKey(cert, key);
            if (leaf != null) break;
        }
        if (leaf == null)
            throw new UserException(T(
                "Der private Schlüssel passt zu keinem der Zertifikate. Bitte prüfen, ob Zertifikat und Schlüssel zusammengehören.",
                "The private key does not match any of the certificates. Please check that certificate and key belong together."));

        var chain = OrderChain(leaf, certs.Where(c => c.Thumbprint != leaf.Thumbprint).ToList());

        var output = new X509Certificate2Collection { leaf };
        foreach (var c in chain) output.Add(c);

        var pbe = encryption == PfxEncryption.Aes256
            ? Pkcs12ExportPbeParameters.Pbes2Aes256Sha256
            : Pkcs12ExportPbeParameters.Pkcs12TripleDesSha1;

        byte[] pfx = output.ExportPkcs12(pbe, pfxPassword);

        // Cross-check: can the new file be opened again?
        var check = X509CertificateLoader.LoadPkcs12Collection(pfx, pfxPassword, X509KeyStorageFlags.EphemeralKeySet);
        if (!check.Cast<X509Certificate2>().Any(c => c.HasPrivateKey))
            throw new UserException(T(
                "Interner Fehler: Die erzeugte PFX-Datei enthält keinen privaten Schlüssel.",
                "Internal error: the generated PFX file contains no private key."));

        File.WriteAllBytes(pfxPath, pfx);
        return new ConversionResult(leaf, true, chain.Count, [pfxPath]);
    }

    // ------------------------------------------------------------------ PFX -> PEM

    public static ConversionResult PfxToPem(
        string pfxPath,
        string? pfxPassword,
        string outDir,
        string baseName,
        bool combined,
        string? keyPassword,
        Func<IReadOnlyList<string>, bool> confirmOverwrite)
    {
        var all = LoadPfx(File.ReadAllBytes(pfxPath), pfxPassword);
        if (all.Count == 0)
            throw new UserException(T("Die PFX-Datei enthält keine Zertifikate.", "The PFX file contains no certificates."));

        var leaf = all.FirstOrDefault(c => c.HasPrivateKey) ?? FindLeaf(all);
        var chain = OrderChain(leaf, all.Where(c => c.Thumbprint != leaf.Thumbprint).ToList());

        string? keyPem = leaf.HasPrivateKey ? ExportPrivateKeyPem(leaf, keyPassword) : null;
        string leafPem = leaf.ExportCertificatePem() + "\n";
        string chainPem = string.Concat(chain.Select(c => c.ExportCertificatePem() + "\n"));

        var files = new List<(string Path, string Content)>();
        if (combined)
        {
            files.Add((Path.Combine(outDir, baseName + ".pem"), (keyPem ?? "") + leafPem + chainPem));
        }
        else
        {
            files.Add((Path.Combine(outDir, baseName + ".crt"), leafPem));
            if (keyPem != null) files.Add((Path.Combine(outDir, baseName + ".key"), keyPem));
            if (chain.Count > 0)
            {
                files.Add((Path.Combine(outDir, baseName + ".chain.crt"), chainPem));
                files.Add((Path.Combine(outDir, baseName + ".fullchain.crt"), leafPem + chainPem));
            }
        }

        var existing = files.Select(f => f.Path).Where(File.Exists).ToList();
        if (existing.Count > 0 && !confirmOverwrite(existing))
            throw new OperationCanceledException();

        Directory.CreateDirectory(outDir);
        foreach (var (path, content) in files)
            File.WriteAllText(path, content.Replace("\r\n", "\n"), new UTF8Encoding(false)); // UTF-8 without BOM, LF

        return new ConversionResult(leaf, keyPem != null, chain.Count, files.Select(f => f.Path).ToList());
    }

    // ------------------------------------------------------------------ Helpers

    /// <summary>One-line summary of a certificate: name, expiry date, key algorithm.</summary>
    public static string Describe(X509Certificate2 c)
    {
        var sb = new StringBuilder();
        sb.Append(c.GetNameInfo(X509NameType.SimpleName, false));
        sb.Append("  |  ").Append(T("gültig bis ", "valid until ")).Append(Date(c.NotAfter));
        sb.Append("  |  ").Append(c.PublicKey.Oid.FriendlyName);
        if (c.NotAfter < DateTime.Now) sb.Append("  |  ").Append(T("ACHTUNG: abgelaufen!", "WARNING: expired!"));
        return sb.ToString();
    }

    private static string ReadText(string path)
    {
        if (!File.Exists(path)) throw new UserException(T("Datei nicht gefunden: ", "File not found: ") + path);
        return File.ReadAllText(path);
    }

    /// <summary>Reads all certificates from a PEM file (or a single DER file).</summary>
    private static List<X509Certificate2> LoadCertificates(string path)
    {
        if (!File.Exists(path)) throw new UserException(T("Datei nicht gefunden: ", "File not found: ") + path);
        byte[] bytes = File.ReadAllBytes(path);
        string text = Encoding.UTF8.GetString(bytes);
        string name = Path.GetFileName(path);

        if (text.Contains("-----BEGIN"))
        {
            var coll = new X509Certificate2Collection();
            try { coll.ImportFromPem(text); }
            catch (CryptographicException ex)
            {
                throw new UserException(T($"Zertifikat in {name} ist beschädigt: ", $"Certificate in {name} is corrupt: ") + ex.Message);
            }
            return coll.Cast<X509Certificate2>().ToList();
        }

        try { return [X509CertificateLoader.LoadCertificate(bytes)]; }
        catch (CryptographicException)
        {
            throw new UserException(T($"{name} ist weder eine PEM- noch eine DER-Zertifikatsdatei.",
                                      $"{name} is neither a PEM nor a DER certificate file."));
        }
    }

    /// <summary>
    /// Key source: pasted text wins, then the key file, otherwise the certificate file itself.
    /// </summary>
    private static AsymmetricAlgorithm ResolveKey(string certPath, string? keyPath, string? keyText, string? password)
    {
        if (!string.IsNullOrWhiteSpace(keyText))
            return LoadPastedKey(keyText.Trim(), password);

        bool fromCert = string.IsNullOrWhiteSpace(keyPath);
        string keyPem = ReadText(fromCert ? certPath : keyPath!);
        if (!keyPem.Contains("PRIVATE KEY-----"))
        {
            throw new UserException(fromCert
                ? T("Die Zertifikatsdatei enthält keinen privaten Schlüssel. Bitte die Schlüsseldatei auswählen oder den Schlüssel als Text einfügen.",
                    "The certificate file contains no private key. Please select the key file or paste the key as text.")
                : T("In der Schlüsseldatei wurde kein privater Schlüssel gefunden (erwartet: -----BEGIN ... PRIVATE KEY-----).",
                    "No private key was found in the key file (expected: -----BEGIN ... PRIVATE KEY-----)."));
        }
        return LoadPrivateKey(keyPem, password);
    }

    /// <summary>Pasted key: full PEM text, or just the Base64 block without header/footer lines.</summary>
    private static AsymmetricAlgorithm LoadPastedKey(string text, string? password)
    {
        if (text.Contains("-----BEGIN"))
        {
            if (!text.Contains("PRIVATE KEY-----"))
                throw new UserException(T(
                    "Der eingefügte Text enthält keinen privaten Schlüssel (erwartet: -----BEGIN ... PRIVATE KEY-----). Möglicherweise wurde ein Zertifikat oder ein öffentlicher Schlüssel eingefügt.",
                    "The pasted text contains no private key (expected: -----BEGIN ... PRIVATE KEY-----). You may have pasted a certificate or a public key."));
            return LoadPrivateKey(text, password);
        }

        string b64 = new(text.Where(c => !char.IsWhiteSpace(c)).ToArray());
        byte[] der;
        try { der = Convert.FromBase64String(b64); }
        catch (FormatException)
        {
            throw new UserException(T(
                "Der eingefügte Text ist kein gültiger Schlüssel. Erwartet wird PEM-Text, der mit -----BEGIN ... PRIVATE KEY----- beginnt.",
                "The pasted text is not a valid key. Expected PEM text starting with -----BEGIN ... PRIVATE KEY-----."));
        }

        // Without a header we do not know the format, so try the usual ones.
        string[] labels = string.IsNullOrEmpty(password)
            ? ["PRIVATE KEY", "RSA PRIVATE KEY", "EC PRIVATE KEY"]
            : ["ENCRYPTED PRIVATE KEY"];
        UserException? last = null;
        foreach (var label in labels)
        {
            try { return LoadPrivateKey(PemEncoding.WriteString(label, der), password); }
            catch (UserException ex) { last = ex; }
        }
        throw last!;
    }

    private static AsymmetricAlgorithm LoadPrivateKey(string pem, string? password)
    {
        if (pem.Contains("Proc-Type: 4,ENCRYPTED"))
            throw new UserException(T(
                "Der Schlüssel ist im alten OpenSSL-Format verschlüsselt (Proc-Type: 4,ENCRYPTED), das Windows nicht lesen kann.\n" +
                "Bitte vorher umwandeln, z. B.:  openssl pkcs8 -topk8 -in alt.key -out neu.key",
                "The key is encrypted in the legacy OpenSSL format (Proc-Type: 4,ENCRYPTED), which Windows cannot read.\n" +
                "Please convert it first, e.g.:  openssl pkcs8 -topk8 -in old.key -out new.key"));

        bool encrypted = pem.Contains("-----BEGIN ENCRYPTED PRIVATE KEY-----");
        if (encrypted && string.IsNullOrEmpty(password))
            throw new UserException(T(
                "Der private Schlüssel ist verschlüsselt – bitte das Schlüssel-Passwort angeben.",
                "The private key is encrypted – please enter the key password."));

        // PKCS#8 only reveals the algorithm inside, so simply try each supported one.
        Func<AsymmetricAlgorithm>[] factories = [() => RSA.Create(), () => ECDsa.Create(), () => DSA.Create()];
        foreach (var create in factories)
        {
            var key = create();
            try
            {
                if (encrypted) key.ImportFromEncryptedPem(pem, password);
                else key.ImportFromPem(pem);
                return key;
            }
            catch (Exception ex) when (ex is CryptographicException or ArgumentException)
            {
                key.Dispose();
            }
        }

        throw new UserException(encrypted
            ? T("Der private Schlüssel konnte nicht entschlüsselt werden – Passwort falsch oder Schlüsseltyp nicht unterstützt (RSA, ECDSA, DSA).",
                "The private key could not be decrypted – wrong password or unsupported key type (RSA, ECDSA, DSA).")
            : T("Der private Schlüssel konnte nicht gelesen werden – Schlüsseltyp nicht unterstützt (RSA, ECDSA, DSA) oder Datei beschädigt.",
                "The private key could not be read – unsupported key type (RSA, ECDSA, DSA) or corrupt file."));
    }

    /// <summary>Returns a copy of the certificate with the key attached, or null if the key does not match.</summary>
    private static X509Certificate2? TryAttachKey(X509Certificate2 cert, AsymmetricAlgorithm key)
    {
        try
        {
            return key switch
            {
                RSA rsa => cert.GetRSAPublicKey() == null ? null : cert.CopyWithPrivateKey(rsa),
                ECDsa ec => cert.GetECDsaPublicKey() == null ? null : cert.CopyWithPrivateKey(ec),
                DSA dsa => cert.GetDSAPublicKey() == null ? null : cert.CopyWithPrivateKey(dsa),
                _ => null,
            };
        }
        catch (Exception ex) when (ex is ArgumentException or CryptographicException)
        {
            return null; // key does not belong to this certificate
        }
    }

    private static List<X509Certificate2> LoadPfx(byte[] data, string? password)
    {
        // EphemeralKeySet: Windows does not write key files to disk.
        const X509KeyStorageFlags flags = X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet;
        // Empty field: try both "" and "no password" – PKCS#12 treats them differently.
        string?[] candidates = string.IsNullOrEmpty(password) ? ["", null] : [password];
        CryptographicException? last = null;
        foreach (var pw in candidates)
        {
            try { return X509CertificateLoader.LoadPkcs12Collection(data, pw, flags).Cast<X509Certificate2>().ToList(); }
            catch (CryptographicException ex) { last = ex; }
        }
        throw new UserException(T(
            "Die PFX-Datei konnte nicht geöffnet werden – Passwort falsch oder Datei beschädigt.",
            "The PFX file could not be opened – wrong password or corrupt file.") + $"\n({last?.Message})");
    }

    /// <summary>Exports the private key as PKCS#8 PEM (optionally encrypted).</summary>
    private static string ExportPrivateKeyPem(X509Certificate2 cert, string? password)
    {
        AsymmetricAlgorithm key = (AsymmetricAlgorithm?)cert.GetRSAPrivateKey()
            ?? (AsymmetricAlgorithm?)cert.GetECDsaPrivateKey()
            ?? (AsymmetricAlgorithm?)cert.GetDSAPrivateKey()
            ?? throw new UserException(T(
                "Der Schlüsseltyp im PFX wird nicht unterstützt (RSA, ECDSA, DSA).",
                "The key type in the PFX is not supported (RSA, ECDSA, DSA)."));

        using (key)
        {
            if (!string.IsNullOrEmpty(password))
            {
                var pbe = new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 100_000);
                return key.ExportEncryptedPkcs8PrivateKeyPem(password, pbe) + "\n";
            }

            // Windows often only allows an *encrypted* export of keys loaded from a PFX.
            // Workaround: export encrypted with a random one-time password, import into a
            // fresh key object, and export that one unencrypted.
            string tmp = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            var tmpPbe = new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 1);
            byte[] enc = key.ExportEncryptedPkcs8PrivateKey(tmp, tmpPbe);

            using AsymmetricAlgorithm fresh = key switch
            {
                RSA => RSA.Create(),
                ECDsa => ECDsa.Create(),
                _ => DSA.Create(),
            };
            fresh.ImportEncryptedPkcs8PrivateKey(tmp, enc, out _);
            return fresh.ExportPkcs8PrivateKeyPem() + "\n";
        }
    }

    /// <summary>Orders the chain from the leaf's issuer up to the root.</summary>
    private static List<X509Certificate2> OrderChain(X509Certificate2 leaf, List<X509Certificate2> others)
    {
        var remaining = new List<X509Certificate2>(others);
        var ordered = new List<X509Certificate2>();
        var current = leaf;
        while (true)
        {
            if (current.SubjectName.RawData.AsSpan().SequenceEqual(current.IssuerName.RawData)) break; // self-signed
            var issuer = remaining.FirstOrDefault(c => c.SubjectName.RawData.AsSpan().SequenceEqual(current.IssuerName.RawData));
            if (issuer == null) break;
            ordered.Add(issuer);
            remaining.Remove(issuer);
            current = issuer;
        }
        ordered.AddRange(remaining);
        return ordered;
    }

    /// <summary>Without a private key: the certificate that has not issued any other one.</summary>
    private static X509Certificate2 FindLeaf(List<X509Certificate2> certs) =>
        certs.FirstOrDefault(c => !certs.Any(o => o != c && o.IssuerName.RawData.AsSpan().SequenceEqual(c.SubjectName.RawData)))
        ?? certs[0];
}
