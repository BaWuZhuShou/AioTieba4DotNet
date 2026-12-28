#nullable enable
using System;
using System.Threading.Tasks;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Internal;
using AioTieba4DotNet.Modules;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.WebSockets;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Behavior.Threads.ThreadReadFixtures;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Users;

internal static class UserTestFixture
{
    internal static UserModule CreateUsers(TiebaClientSession session)
    {
        var dispatcher = new TiebaOperationDispatcher(session);
        return new UserModule(new UserProtocol(dispatcher, new ForumIdentityResolver(dispatcher, new ForumInfoCache())));
    }

    internal static async Task<(T Result, byte[] Request)> CaptureAsync<T>(TiebaTransportMode mode, IMessage response,
        string path, int command, Func<IUserModule, Task<T>> execute, bool authenticated = false)
    {
        var bytes = response.ToByteArray();
        var http = new RecordingHttpCore(bytes);
        var ws = new RecordingWsCore(() =>
        {
            Assert.AreEqual(0, http.SendAppProtoCount);
            if (mode == TiebaTransportMode.Auto)
                throw new TiebaWebSocketUnavailableException("offline");
            return CreateWsResponse(bytes);
        });
        var options = new TiebaOptions { TransportMode = mode, Bduss = authenticated ? ValidBduss : null };
        using var session = new TiebaClientSession(options, http, ws);

        var result = await execute(CreateUsers(session));

        Assert.AreEqual(mode == TiebaTransportMode.Http ? 0 : 1, ws.SendCount);
        Assert.AreEqual(mode == TiebaTransportMode.WebSocketOnly ? 0 : 1, http.SendAppProtoCount);
        if (mode != TiebaTransportMode.Http)
            Assert.AreEqual(command, ws.LastCommand);
        if (mode == TiebaTransportMode.WebSocketOnly)
            return (result, ws.LastWsData);

        Assert.AreEqual($"{path}?cmd={command}", http.LastUri?.PathAndQuery);
        if (mode == TiebaTransportMode.Auto)
            CollectionAssert.AreEqual(ws.LastWsData, http.LastAppProtoData);
        return (result, http.LastAppProtoData);
    }
}
