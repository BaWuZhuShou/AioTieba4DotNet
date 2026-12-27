using AioTieba4DotNet.Models.Shared;

namespace AioTieba4DotNet.Protocols;

internal static class SelfProfile
{
    internal static UserInfo Merge(UserInfo initNickname, UserInfo moIndex)
    {
        return new UserInfo
        {
            UserId = moIndex.UserId,
            Portrait = moIndex.Portrait,
            UserName = string.IsNullOrEmpty(initNickname.UserName) ? moIndex.UserName : initNickname.UserName,
            NickNameOld = initNickname.NickNameOld,
            NickNameNew = moIndex.NickNameNew,
            TiebaUid = initNickname.TiebaUid,
            Gender = moIndex.Gender,
            PostNum = moIndex.PostNum,
            FanNum = moIndex.FanNum,
            FollowNum = moIndex.FollowNum,
            ForumNum = moIndex.ForumNum,
            Sign = moIndex.Sign,
            IsVip = moIndex.IsVip
        };
    }
}
