#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ProtoGenerator;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Generator;

internal sealed class RecordingProtocExecutor(Func<ProtoGenerationTarget, ProtoExecutionResult>? generate = null)
    : IProtocExecutor
{
    public List<string> Paths { get; } = [];
    public List<string> ProtocPaths { get; } = [];

    public Task<ProtoExecutionResult> GenerateAsync(string protocPath, string baseProtobufDirectory,
        ProtoGenerationTarget target, CancellationToken cancellationToken)
    {
        Paths.Add(target.ProjectRelativePath);
        ProtocPaths.Add(protocPath);
        return Task.FromResult(generate?.Invoke(target) ?? new ProtoExecutionResult(true, "", "", null));
    }
}
