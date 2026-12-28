#nullable enable
using AioTieba4DotNet.Internal;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Transport;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Admins;

internal static class AdminTestFixture
{
    internal static AdminProtocol CreateProtocol(TiebaClientSession session)
    {
        var dispatcher = new TiebaOperationDispatcher(session);
        return new AdminProtocol(dispatcher, new ForumIdentityResolver(dispatcher, new ForumInfoCache()));
    }
}
