#nullable enable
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
        return Task.FromResult(new UserInfo { UserId = 1, UserName = "self" });
    }

    public Task<UserInfoPf> GetProfileAsync(int userId, CancellationToken cancellationToken = default)
    {
        Calls.Add($"profile:{userId}");
        return Task.FromResult(new UserInfoPf { UserId = userId, VImage = new() });
    }
}
