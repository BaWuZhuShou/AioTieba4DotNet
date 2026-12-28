#nullable enable
using AioTieba4DotNet.Internal;
using AioTieba4DotNet.Modules;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Transport;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Forums;

internal static class ForumTestFixture
{
    internal static ForumModule CreateForums(TiebaClientSession session)
    {
        var dispatcher = new TiebaOperationDispatcher(session);
        var resolver = new ForumIdentityResolver(dispatcher, new ForumInfoCache());
        return new ForumModule(new ForumProtocol(dispatcher, resolver));
    }
}
