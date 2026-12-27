using AioTieba4DotNet.Transport;

namespace AioTieba4DotNet.Protocols;

internal interface IAdminForumLookup
{
    Task<ulong> ResolveFidForOperationAsync(string operationName, TiebaOperationCapabilities capabilities,
        string fname, CancellationToken cancellationToken);
}
