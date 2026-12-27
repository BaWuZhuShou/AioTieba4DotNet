#nullable enable
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace AioTieba4DotNet.Tests.Governance.Support;

internal sealed class ControlledHttpHandler(
    Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
{
    private int _sendCount;
    private int _disposeCount;

    internal int SendCount => Volatile.Read(ref _sendCount);
    internal int DisposeCount => Volatile.Read(ref _disposeCount);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _sendCount);
        return send(request, cancellationToken);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Interlocked.Increment(ref _disposeCount);
        base.Dispose(disposing);
    }
}
