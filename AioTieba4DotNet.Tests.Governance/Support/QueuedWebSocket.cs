#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.Http;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SessionAccount = AioTieba4DotNet.Session.Account;

namespace AioTieba4DotNet.Tests.Governance.Support;

internal sealed class QueuedWebSocket : ITiebaWsCore
{
    private readonly Queue<(int Command, Func<byte[], IMessage> Respond,
        Func<CancellationToken, Task>? BeforeReply)> _steps = new();

    internal int ConnectionCount { get; private set; }
    internal List<(int Command, bool Encrypt, byte[] Data, CancellationToken Token)> Requests { get; } = [];

    public SessionAccount? Account { get; private set; }

    internal TiebaClientSession CreateSession(ForumLookupTestTransport transport,
        TiebaTransportMode mode = TiebaTransportMode.Auto)
    {
        var options = new TiebaOptions { Bduss = TransportFixtures.ValidBduss, TransportMode = mode };
        var http = new HttpCore(options, transport.CreateClient(nameof(QueuedWebSocket)));
        return new TiebaClientSession(options, http, this);
    }

    internal void Expect(int command, Func<byte[], IMessage> respond, Func<CancellationToken, Task>? beforeReply = null)
        => _steps.Enqueue((command, respond, beforeReply));

    internal void AssertComplete() => Assert.IsEmpty(_steps);

    public void SetAccount(SessionAccount newAccount) => Account = newAccount;

    public Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ConnectionCount++;
        Assert.IsNotEmpty(_steps, "Unexpected WebSocket initialization.");
        return Task.CompletedTask;
    }

    public async Task<WSRes> SendAsync(int cmd, byte[] data, bool encrypt = true,
        CancellationToken cancellationToken = default)
    {
        Requests.Add((cmd, encrypt, data, cancellationToken));
        var step = _steps.Dequeue();
        Assert.AreEqual(step.Command, cmd);
        var response = step.Respond(data).ToByteString();
        if (step.BeforeReply is not null)
            await step.BeforeReply(cancellationToken);

        return new WSRes { Payload = new WSRes.Types.Payload { Data = response } };
    }

    public Task SendAsync(WSReq req, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public IAsyncEnumerable<WSRes> ListenAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task CloseAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}
