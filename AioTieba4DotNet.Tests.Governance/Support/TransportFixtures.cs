#nullable enable
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Transport;
using Google.Protobuf;
using SessionAccount = AioTieba4DotNet.Session.Account;

namespace AioTieba4DotNet.Tests.Governance.Support;

internal static class TransportFixtures
{
    internal static readonly string ValidBduss = new('b', 192);

    internal static WSRes CreateWsResponse(byte[] responseBytes)
    {
        return new WSRes
        {
            Payload = new WSRes.Types.Payload { Data = ByteString.CopyFrom(responseBytes) }
        };
    }

    internal sealed class RecordingHttpCore(byte[] responseBytes) : ITiebaHttpCore
    {
        public SessionAccount? Account { get; private set; }

        public HttpClient HttpClient => throw new NotSupportedException();

        public byte[] LastAppProtoData { get; private set; } = [];

        public Uri? LastUri { get; private set; }

        public int SendAppProtoCount { get; private set; }

        public void SetAccount(SessionAccount newAccount)
        {
            Account = newAccount;
        }

        public Task<string> SendAsync(Func<HttpRequestMessage> requestFactory, bool allowRetry = false,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<string> SendAppFormAsync(Uri uri, List<KeyValuePair<string, string>> data,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<byte[]> SendAppProtoAsync(Uri uri, byte[] data, CancellationToken cancellationToken = default)
        {
            LastUri = uri;
            SendAppProtoCount++;
            LastAppProtoData = (byte[])data.Clone();
            return Task.FromResult(responseBytes);
        }

        public Task<string> SendWebGetAsync(Uri uri, List<KeyValuePair<string, string>> parameters,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<string> SendWebFormAsync(Uri uri, List<KeyValuePair<string, string>> data,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }
    }

    internal sealed class RecordingWsCore(Func<WSRes> responseFactory) : ITiebaWsCore
    {
        public SessionAccount? Account { get; private set; }

        public int ConnectCount { get; private set; }

        public byte[] LastWsData { get; private set; } = [];

        public int LastCommand { get; private set; }

        public int SendCount { get; private set; }

        public void SetAccount(SessionAccount newAccount)
        {
            Account = newAccount;
        }

        public Task ConnectAsync(CancellationToken cancellationToken = default)
        {
            ConnectCount++;
            return Task.CompletedTask;
        }

        public Task SendAsync(WSReq req, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<WSRes> SendAsync(int cmd, byte[] data, bool encrypt = true,
            CancellationToken cancellationToken = default)
        {
            LastCommand = cmd;
            SendCount++;
            LastWsData = (byte[])data.Clone();
            return Task.FromResult(responseFactory());
        }

        public async IAsyncEnumerable<WSRes> ListenAsync(
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }

        public Task CloseAsync(CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }
}
