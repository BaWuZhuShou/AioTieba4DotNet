#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Models.Shared;
using AioTieba4DotNet.Models.Users;
using AioTieba4DotNet.Protocols;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Messages;

internal sealed class RecordingMessageUsers(long panelUserId) : IMessageUserQueries
{
    internal List<string> Calls { get; } = [];
    internal UserInfo SelfInfo { get; init; } = new() { UserId = 1, UserName = "self" };
    internal Queue<UserInfoPf> Profiles { get; } = new();
    internal Action? BeforeProfileReturn { get; init; }
    internal List<CancellationToken> QueryTokens { get; } = [];
    internal CancellationToken PanelToken { get; private set; }

    public Task<UserInfo> GetPanelInfoAsync(string nameOrPortrait, CancellationToken cancellationToken = default)
    {
        Calls.Add($"panel:{nameOrPortrait}");
        PanelToken = cancellationToken;
        return Task.FromResult(new UserInfo { UserId = panelUserId, UserName = nameOrPortrait });
    }

    public Task<UserInfo> GetSelfInfoAsync(CancellationToken cancellationToken = default)
    {
        Calls.Add("self");
        QueryTokens.Add(cancellationToken);
        return Task.FromResult(SelfInfo);
    }

    public Task<UserInfoPf> GetProfileAsync(int userId, CancellationToken cancellationToken = default)
    {
        Calls.Add($"profile:{userId}");
        QueryTokens.Add(cancellationToken);
        BeforeProfileReturn?.Invoke();
        return Task.FromResult(Profiles.Dequeue());
    }
}
