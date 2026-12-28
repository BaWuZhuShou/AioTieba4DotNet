#nullable enable
using AioTieba4DotNet.Internal;
using AioTieba4DotNet.Modules;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Transport;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Threads;

internal static class ThreadTestFixture
{
    internal static ThreadModule CreateModuleWithEmptyCache(TiebaClientSession session)
    {
        var dispatcher = new TiebaOperationDispatcher(session);
        var identities = new ForumIdentityResolver(dispatcher, new ForumInfoCache());
        return new ThreadModule(new ThreadProtocol(dispatcher, identities, new ForumProtocol(dispatcher, identities)));
    }
}
