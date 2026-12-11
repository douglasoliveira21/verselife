using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace LifeVerse.FinancialCore.Security;

/// <summary>
/// The mutual TLS of the Core: the Core shows its server certificate, and every caller must show a client certificate signed by the Core's own
/// certificate authority, whose name (CN) is in the list of allowed callers. Nothing else can open a connection, and the name is who the caller is
/// in the ledger and the audit ("lifeverse-api"). The certificates are made once by <c>--make-certs</c>; the private key of the authority never
/// needs to leave the machine that made them.
/// </summary>
public static class Certificates
{
    /// <summary>True when the client certificate was issued by our authority (and only by it) and is in force now.</summary>
    public static bool IssuedBy(X509Certificate2 client, X509Certificate2 authority)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust; chain.ChainPolicy.CustomTrustStore.Add(authority);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck; chain.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;
        chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.2")); // client authentication
        return chain.Build(client) && chain.ChainElements[^1].Certificate.Thumbprint == authority.Thumbprint;
    }

    /// <summary>
    /// A certificate from the configuration: <c>{key}</c> is a file path; <c>{key}Base64</c> is the file itself in base 64 (for panels where a
    /// secret is an environment variable, not a file). PFX with <paramref name="password"/>, or a PEM/DER public certificate when there is no private key.
    /// </summary>
    public static X509Certificate2? Load(IConfiguration config, string key, string? password, bool withKey)
    {
        byte[]? bytes = null;
        if (config[key] is { Length: > 0 } path) bytes = File.ReadAllBytes(path);
        else if (config[key + "Base64"] is { Length: > 0 } text) bytes = Convert.FromBase64String(text.Trim());
        if (bytes is null) return null;
        return withKey ? X509CertificateLoader.LoadPkcs12(bytes, password) : X509CertificateLoader.LoadCertificate(bytes);
    }

    /// <summary>The caller's name: the CN of its certificate.</summary>
    public static string NameOf(X509Certificate2 certificate) => certificate.GetNameInfo(X509NameType.SimpleName, false) ?? string.Empty;

    /// <summary>
    /// Makes the authority, the Core's server certificate (for the given host names) and one client certificate per caller, as PFX files with the
    /// given password, plus ca.crt (public). Valid for <paramref name="years"/> years.
    /// </summary>
    public static IReadOnlyList<string> Make(string directory, string password, IReadOnlyList<string> hosts, IReadOnlyList<string> clients, int years = 2)
    {
        Directory.CreateDirectory(directory); var written = new List<string>(); var now = DateTimeOffset.UtcNow.AddMinutes(-5); var until = now.AddYears(years);
        using var caKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var caRequest = new CertificateRequest("CN=LifeVerse Financial Core CA", caKey, HashAlgorithmName.SHA256);
        caRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        caRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        caRequest.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(caRequest.PublicKey, false));
        using var ca = caRequest.CreateSelfSigned(now, until.AddDays(1));
        Write(Path.Combine(directory, "ca.pfx"), ca.Export(X509ContentType.Pfx, password)); Write(Path.Combine(directory, "ca.crt"), System.Text.Encoding.ASCII.GetBytes(ca.ExportCertificatePem()));

        X509Certificate2 Issue(string name, bool server)
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var request = new CertificateRequest("CN=" + name, key, HashAlgorithmName.SHA256);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(server ? "1.3.6.1.5.5.7.3.1" : "1.3.6.1.5.5.7.3.2")], true));
            if (server) { var san = new SubjectAlternativeNameBuilder(); foreach (var host in hosts) { if (System.Net.IPAddress.TryParse(host, out var ip)) san.AddIpAddress(ip); else san.AddDnsName(host); } request.CertificateExtensions.Add(san.Build()); }
            var serial = new byte[16]; RandomNumberGenerator.Fill(serial); serial[0] &= 0x7F;
            using var signed = request.Create(ca, now, until, serial);
            return signed.CopyWithPrivateKey(key);
        }

        using (var server = Issue(hosts[0], true)) Write(Path.Combine(directory, "server.pfx"), server.Export(X509ContentType.Pfx, password));
        foreach (var client in clients) using (var c = Issue(client, false)) Write(Path.Combine(directory, client + ".pfx"), c.Export(X509ContentType.Pfx, password));
        return written;

        // each file also in base 64, ready to paste into an environment variable (…Base64)
        void Write(string path, byte[] bytes) { File.WriteAllBytes(path, bytes); File.WriteAllText(path + ".base64.txt", Convert.ToBase64String(bytes)); written.Add(path); }
    }
}
