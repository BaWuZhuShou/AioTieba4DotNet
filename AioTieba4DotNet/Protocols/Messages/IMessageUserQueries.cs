using AioTieba4DotNet.Models.Shared;
using AioTieba4DotNet.Models.Users;

namespace AioTieba4DotNet.Protocols;

internal interface IMessageUserQueries
{
    Task<UserInfo> GetPanelInfoAsync(string nameOrPortrait, CancellationToken cancellationToken = default);

    Task<UserInfo> GetSelfInfoAsync(CancellationToken cancellationToken = default);

    Task<UserInfoPf> GetProfileAsync(int userId, CancellationToken cancellationToken = default);
}
