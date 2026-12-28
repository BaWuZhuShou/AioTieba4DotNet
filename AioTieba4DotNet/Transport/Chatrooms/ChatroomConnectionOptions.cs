using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace AioTieba4DotNet.Transport.Chatrooms;

internal sealed class ChatroomConnectionOptions(string host, int port)
{
    internal static ChatroomConnectionOptions Default { get; } = new("common.lcs.baidu.com", 443);

    internal string Host { get; } = host;
    internal int Port { get; } = port;
    internal Func<TcpClient> CreateTcpClient { get; init; } = static () => new TcpClient(AddressFamily.InterNetwork);
    internal Func<HttpClient> CreateTokenClient { get; init; } = static () => new HttpClient();
    internal X509ChainPolicy? CertificateChainPolicy { get; init; }

    internal SslClientAuthenticationOptions CreateTlsOptions() => new()
    {
        TargetHost = Host,
        EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
        CertificateRevocationCheckMode = X509RevocationMode.Online,
        CertificateChainPolicy = CertificateChainPolicy
    };
}
