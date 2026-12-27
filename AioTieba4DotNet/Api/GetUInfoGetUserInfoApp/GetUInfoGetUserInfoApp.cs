using AioTieba4DotNet.Internal;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models.Shared;
using AioTieba4DotNet.Transport;
using Google.Protobuf;

namespace AioTieba4DotNet.Api.GetUInfoGetUserInfoApp;

/// <summary>
///     获取用户基础信息的 API (App端)
/// </summary>
/// <param name="httpCore">Http 核心组件</param>
/// <param name="wsCore">用于发送 WebSocket 请求的核心组件。</param>
internal sealed class GetUInfoGetUserInfoApp(ITiebaHttpCore httpCore, ITiebaWsCore wsCore)
{
    private const int Cmd = 303024;

    private static byte[] PackProto(int userId)
    {
        var reqProto = new GetUserInfoReqIdl { Data = new GetUserInfoReqIdl.Types.DataReq { UserId = userId } };
        return reqProto.ToByteArray();
    }

    private static UserInfo ParseBody(byte[] body)
    {
        var resProto = GetUserInfoResIdl.Parser.ParseFrom(body);
        ApiResponseValidator.CheckError(resProto.Error.Errorno, resProto.Error.Errmsg);

        var dataUser = resProto.Data.User;
        return UserInfoGuInfoAppMapper.FromTbData(dataUser);
    }

    /// <summary>
    ///     发送获取用户基础信息请求
    /// </summary>
    /// <param name="userId">用户 ID (uid)</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户基础信息</returns>
    public Task<UserInfo> RequestAsync(int userId, CancellationToken cancellationToken = default)
    {
        return RequestHttpAsync(userId, cancellationToken);
    }

    public async Task<UserInfo> RequestHttpAsync(int userId, CancellationToken cancellationToken = default)
    {
        var data = PackProto(userId);
        var requestUri = new UriBuilder("http", Const.AppBaseHost, 80, "/c/u/user/getuserinfo") { Query = $"cmd={Cmd}" }
            .Uri;
        var result = await httpCore.SendAppProtoAsync(requestUri, data, cancellationToken);
        return ParseBody(result);
    }

    public async Task<UserInfo> RequestWsAsync(int userId, CancellationToken cancellationToken = default)
    {
        var data = PackProto(userId);
        var response = await wsCore.SendAsync(Cmd, data, cancellationToken: cancellationToken);
        return ParseBody(response.Payload.Data.ToByteArray());
    }
}
