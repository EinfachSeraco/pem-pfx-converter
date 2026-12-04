using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PemPfxConverter.Tests;

public sealed class ConverterTests : IClassFixture<TestPki>, IDisposable
{
    private readonly TestPki pki;
    private readonly string outDir = Directory.CreateTempSubdirectory("pempfx-out-").FullName;

    public ConverterTests(TestPki pki)
    {
        this.pki = pki;
        Lang.Current = Language.English;
    }

    public void Dispose()
    {
        try { Directory.Delete(outDir, true); } catch (IOException) { }
    }

    private string Out(string name) => Path.Combine(outDir, name);

    private ConversionResult ToPfx(string cert, string? key = null, string? keyText = null, string? keyPw = null,
                                   string? chain = null, string pfxPw = "pw1", PfxEncryption enc = PfxEncryption.Aes256, string outName = "out.pfx") =>
        Converter.PemToPfx(pki.P(cert), key == null ? null : pki.P(key), keyText, keyPw, chain == null ? null : pki.P(chain), Out(outName), pfxPw, enc);

    private static X509Certificate2Collection Open(string pfx, string pw) =>
        X509CertificateLoader.LoadPkcs12CollectionFromFile(pfx, pw, X509KeyStorageFlags.EphemeralKeySet);

    // ------------------------------------------------------------------ PEM -> PFX

    [Theory]
    [InlineData(PfxEncryption.Aes256)]
    [InlineData(PfxEncryption.TripleDes)]
    public void PemToPfx_WithChain_ContainsKeyAndOrderedChain(PfxEncryption enc)
    {
        var r = ToPfx("leaf.crt", "leaf.key", chain: "chain.crt", enc: enc);

        Assert.Equal(2, r.ChainCount);
        var pfx = Open(r.Files[0], "pw1");
        Assert.Equal(3, pfx.Count);
        Assert.Contains(pfx.Cast<X509Certificate2>(), c => c.HasPrivateKey && c.Subject == "CN=www.example.test");
    }

    [Fact]
    public void PemToPfx_CombinedFile_FindsLeafEvenIfRootComesFirst()
    {
        var r = ToPfx("combined.pem");
        Assert.Equal("CN=www.example.test", r.Leaf.Subject);
        Assert.Equal(2, r.ChainCount);
    }

    [Fact] public void PemToPfx_DerCertificate() => ToPfx("leaf.der", "leaf.key");
    [Fact] public void PemToPfx_EncryptedKey() => ToPfx("leaf.crt", "leaf.enc.key", keyPw: TestPki.KeyPassword);
    [Fact] public void PemToPfx_Pkcs1Key() => ToPfx("leaf.crt", "leaf.pkcs1.key");

    [Fact]
    public void PemToPfx_EcKey()
    {
        var r = ToPfx("ec.crt", "ec.key");
        Assert.NotNull(r.Leaf.GetECDsaPublicKey());
    }

    [Fact]
    public void PemToPfx_WithoutPassword_CanBeOpened()
    {
        var r = ToPfx("leaf.crt", "leaf.key", pfxPw: "");
        Assert.Contains(Open(r.Files[0], "").Cast<X509Certificate2>(), c => c.HasPrivateKey);
    }

    // ------------------------------------------------------------------ Pasted key text

    [Theory]
    [InlineData("leaf.key")]
    [InlineData("leaf.pkcs1.key")]
    public void PastedKey_FullPem(string keyFile) =>
        ToPfx("leaf.crt", keyText: File.ReadAllText(pki.P(keyFile)));

    [Fact]
    public void PastedKey_EcSec1() => ToPfx("ec.crt", keyText: File.ReadAllText(pki.P("ec.key")));

    [Fact]
    public void PastedKey_Encrypted() =>
        ToPfx("leaf.crt", keyText: File.ReadAllText(pki.P("leaf.enc.key")), keyPw: TestPki.KeyPassword);

    [Theory]
    [InlineData("leaf.key")]
    [InlineData("leaf.pkcs1.key")]
    public void PastedKey_Base64Only(string keyFile)
    {
        var b64 = string.Join("\n", File.ReadAllLines(pki.P(keyFile)).Where(l => !l.StartsWith("-----")));
        ToPfx("leaf.crt", keyText: b64);
    }

    [Fact]
    public void PastedKey_WithCrLfAndWhitespace() =>
        ToPfx("leaf.crt", keyText: "\r\n  " + File.ReadAllText(pki.P("leaf.key")).Replace("\n", "\r\n") + "\r\n\r\n");

    [Fact]
    public void PastedKey_WinsOverKeyFile() =>
        ToPfx("leaf.crt", key: "root.key", keyText: File.ReadAllText(pki.P("leaf.key")));

    // ------------------------------------------------------------------ Error messages

    [Fact]
    public void Error_WrongKeyPassword()
    {
        var ex = Assert.Throws<UserException>(() => ToPfx("leaf.crt", "leaf.enc.key", keyPw: "wrong"));
        Assert.Contains("could not be decrypted", ex.Message);
    }

    [Fact]
    public void Error_KeyDoesNotMatch()
    {
        var ex = Assert.Throws<UserException>(() => ToPfx("leaf.crt", "root.key"));
        Assert.Contains("does not match", ex.Message);
    }

    [Fact]
    public void Error_NoKey()
    {
        var ex = Assert.Throws<UserException>(() => ToPfx("leaf.crt"));
        Assert.Contains("contains no private key", ex.Message);
    }

    [Fact]
    public void Error_CertificatePastedInsteadOfKey()
    {
        var ex = Assert.Throws<UserException>(() => ToPfx("leaf.crt", keyText: File.ReadAllText(pki.P("leaf.crt"))));
        Assert.Contains("pasted text contains no private key", ex.Message);
    }

    [Fact]
    public void Error_GarbageText()
    {
        var ex = Assert.Throws<UserException>(() => ToPfx("leaf.crt", keyText: "hello world!"));
        Assert.Contains("not a valid key", ex.Message);
    }

    [Fact]
    public void Error_MessagesAreGermanWhenGermanIsSelected()
    {
        Lang.Current = Language.German;
        try
        {
            var ex = Assert.Throws<UserException>(() => ToPfx("leaf.crt", "root.key"));
            Assert.Contains("passt zu keinem", ex.Message);
        }
        finally { Lang.Current = Language.English; }
    }

    // ------------------------------------------------------------------ PFX -> PEM

    [Theory]
    [InlineData("modern.pfx")]
    [InlineData("legacy.pfx")]
    public void PfxToPem_SeparateFiles(string pfx)
    {
        var r = Converter.PfxToPem(pki.P(pfx), TestPki.PfxPassword, outDir, "site", false, null, _ => true);

        Assert.Equal(["site.crt", "site.key", "site.chain.crt", "site.fullchain.crt"], r.Files.Select(Path.GetFileName));
        Assert.Equal(2, r.ChainCount);

        // The exported key must be the original one and match the certificate.
        using var key = RSA.Create();
        key.ImportFromPem(File.ReadAllText(Out("site.key")));
        using var original = RSA.Create();
        original.ImportFromPem(File.ReadAllText(pki.P("leaf.key")));
        Assert.Equal(original.ExportSubjectPublicKeyInfo(), key.ExportSubjectPublicKeyInfo());

        // fullchain = leaf followed by intermediate and root
        var full = new X509Certificate2Collection();
        full.ImportFromPemFile(Out("site.fullchain.crt"));
        Assert.Equal(["CN=www.example.test", "CN=Test Intermediate CA", "CN=Test Root CA"], full.Select(c => c.Subject));

        // Unix line endings, no BOM
        var bytes = File.ReadAllBytes(Out("site.crt"));
        Assert.NotEqual(0xEF, bytes[0]);
        Assert.DoesNotContain((byte)'\r', bytes);
    }

    [Fact]
    public void PfxToPem_CombinedFile()
    {
        var r = Converter.PfxToPem(pki.P("modern.pfx"), TestPki.PfxPassword, outDir, "all", true, null, _ => true);
        var text = File.ReadAllText(Assert.Single(r.Files));
        Assert.StartsWith("-----BEGIN PRIVATE KEY-----", text);
        Assert.Equal(3, text.Split("BEGIN CERTIFICATE").Length - 1);
    }

    [Fact]
    public void PfxToPem_EcKeyEncrypted()
    {
        Converter.PfxToPem(pki.P("ec.pfx"), TestPki.PfxPassword, outDir, "ec", false, "secret", _ => true);
        var pem = File.ReadAllText(Out("ec.key"));
        Assert.StartsWith("-----BEGIN ENCRYPTED PRIVATE KEY-----", pem);
        using var key = ECDsa.Create();
        key.ImportFromEncryptedPem(pem, "secret");
    }

    [Fact]
    public void PfxToPem_WrongPassword()
    {
        var ex = Assert.Throws<UserException>(() => Converter.PfxToPem(pki.P("modern.pfx"), "wrong", outDir, "x", false, null, _ => true));
        Assert.Contains("could not be opened", ex.Message);
    }

    [Fact]
    public void PfxToPem_OverwriteDeclined_Cancels()
    {
        File.WriteAllText(Out("keep.crt"), "existing");
        Assert.Throws<OperationCanceledException>(() =>
            Converter.PfxToPem(pki.P("modern.pfx"), TestPki.PfxPassword, outDir, "keep", false, null, _ => false));
        Assert.Equal("existing", File.ReadAllText(Out("keep.crt")));
    }

    [Fact]
    public void RoundTrip_PemFromPfx_BackToPfx()
    {
        Converter.PfxToPem(pki.P("modern.pfx"), TestPki.PfxPassword, outDir, "rt", true, null, _ => true);
        var r = Converter.PemToPfx(Out("rt.pem"), null, null, null, null, Out("rt.pfx"), "pw2", PfxEncryption.Aes256);
        Assert.Equal(2, r.ChainCount);
    }
}
