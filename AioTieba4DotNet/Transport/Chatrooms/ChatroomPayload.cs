using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AioTieba4DotNet.Transport.Chatrooms;

internal static class ChatroomPayload
{
    private const string Pkcs7Key = "AFD311832EDEEAEF";
    private const string Pkcs7Iv = "2011121211143000";

    internal static JObject Build(ChatroomSendRequest request, long triggerId, long uk, TimeProvider clock)
    {
        var account = request.Account;
        var selfInfo = request.SelfInfo;
        var forumLevel = request.ForumLevel;
        var chatroomId = request.ChatroomId;
        var forumId = request.ForumId;
        var text = request.Text;
        var mentions = request.Mentions;
        var robotCode = request.RobotCode;

        var portraitWithTimestamp = $"{selfInfo.Portrait}?t={clock.GetUtcNow().ToUnixTimeSeconds()}";
        var name = string.IsNullOrWhiteSpace(selfInfo.NickName) ? selfInfo.ShowName : selfInfo.NickName;
        var bduk = GetBdukFromUserId(selfInfo.UserId.ToString());

        var contentExt = new JObject
        {
            ["main_data"] = BuildMainData(forumLevel.UserLevel, selfInfo.IsVip, selfInfo.GLevel, forumId,
                selfInfo.Portrait, name, clock),
            ["is_sys_msg"] = 0,
            ["version"] = string.Empty,
            ["portrait"] = portraitWithTimestamp,
            ["robot_role"] = 0,
            ["role"] = 0,
            ["send_status"] = 0,
            ["from"] = BlcpChatroomSender.AndroidPlatform,
            ["session_id"] = chatroomId,
            ["type"] = 1,
            ["user_name"] = name,
            ["level"] = forumLevel.UserLevel,
            ["forum_id"] = forumId
        };

        contentExt["content"] = robotCode == -1
            ? JObject.FromObject(new { })
            : JObject.FromObject(new { robot_params = new { scene = "tieba_group_chat", type = robotCode } });

        var textPayload = new JObject
        {
            ["room_id"] = chatroomId.ToString(),
            ["type"] = "0",
            ["to_uid"] = "0",
            ["vip"] = selfInfo.IsVip ? "1" : "0",
            ["name"] = name,
            ["portrait"] = portraitWithTimestamp,
            ["content_type"] = "0",
            ["content_body"] = JsonConvert.SerializeObject(new { text }, Formatting.None),
            ["src"] = string.Empty,
            ["baidu_uk"] = bduk,
            ["ext"] = JsonConvert.SerializeObject(contentExt, Formatting.None)
        };

        if (mentions is { Count: > 0 })
            textPayload["at_data"] = BuildAtData(mentions);

        var content = new JObject { ["text"] = JsonConvert.SerializeObject(textPayload, Formatting.None) };

        return new JObject
        {
            ["method"] = 185,
            ["mcast_id"] = chatroomId,
            ["role"] = 3,
            ["token"] = account.Bduss,
            ["appid"] = BlcpChatroomSender.ChatAppId,
            ["uk"] = uk == 0 ? selfInfo.Uk : uk,
            ["origin_id"] = triggerId,
            ["type"] = 81,
            ["app_safe_ext"] =
                JsonConvert.SerializeObject(new { haotianjing = new { zid = account.ZId ?? string.Empty } },
                    Formatting.None),
            ["content"] = JsonConvert.SerializeObject(content, Formatting.None),
            ["msg_key"] = GetMsgKey(bduk, clock),
            ["account_type"] = 1,
            ["sdk_version"] = BlcpChatroomSender.ChatSdkVersion,
            ["event_list"] = JArray.FromObject(new object[]
            {
                new { @event = "CClickSendBegin", timestamp_ms = 0 },
                new { @event = "CSendBegin", timestamp_ms = 0 },
                new { @event = "CIMSendBegin", timestamp_ms = clock.GetUtcNow().ToUnixTimeMilliseconds() }
            })
        };
    }

    private static JArray BuildAtData(IReadOnlyList<ChatroomMention> mentions)
    {
        var array = new JArray();
        foreach (var mention in mentions)
            array.Add(JObject.FromObject(new
            {
                at_type = "user",
                at_baidu_uk = GetBdukFromUserId(mention.UserId.ToString()),
                at_name = mention.Name,
                at_portrait = mention.Portrait,
                position = mention.Position.ToString()
            }));

        return array;
    }

    private static JArray BuildMainData(int level, bool vip, int gLevel, ulong forumId, string portrait, string name,
        TimeProvider clock)
    {
        var mainData = new JArray();
        if (vip)
            mainData.Add(JObject.FromObject(new
            {
                icon = new
                {
                    height = 75,
                    priority = 2,
                    schema =
                        "https://tieba.baidu.com/mo/q/hybrid-business-vip/tbvip?customfullscreen=1&nonavigationbar=1",
                    type = "1",
                    url = "https://tieba-ares.cdn.bcebos.com/mis/2023-7/1689061482682/13afea50121d.png",
                    width = 75
                },
                type = 2
            }));

        var nameData = new JObject
        {
            ["text"] = new JObject
            {
                ["short_enable"] = 1,
                ["short_length"] = 5,
                ["short_priority"] = 1,
                ["priority"] = 1,
                ["str"] = name,
                ["suffix"] = "...",
                ["type"] = "1"
            },
            ["type"] = 1
        };

        if (vip)
        {
            var textToken = (JObject)nameData["text"]!;
            textToken["text_color"] = JObject.FromObject(new { day = "CAM_X0301", night = "CAM_X0301", type = 2 });
        }

        mainData.Add(nameData);
        mainData.Add(JObject.FromObject(new
        {
            icon = new
            {
                height = 15,
                priority = 5,
                schema =
                    "https://tieba.baidu.com/mo/q/hybrid-main-user/taskCenter?customfullscreen=1&nonavigationbar=1",
                type = "3",
                url = $"local://icon/icon_mask_level_usergrouth_{gLevel}?type=webp",
                width = 24
            },
            type = 2
        }));
        mainData.Add(JObject.FromObject(new
        {
            icon = new
            {
                height = 12,
                priority = 2,
                schema =
                    $"https://tieba.baidu.com/mo/q/wise-bawu-core/forum-level?customfullscreen=1&forum_id={forumId}&nonavigationbar=1&obj_locate=5&portrait={portrait}?t={clock.GetUtcNow().ToUnixTimeSeconds()}",
                type = "4",
                url = $"local://icon/icon_level_{level:00}?type=webp",
                width = 16
            },
            type = 2
        }));

        return mainData;
    }

    private static string GetBdukFromUserId(string userId)
    {
        using var aes = Aes.Create();
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        aes.Key = Encoding.ASCII.GetBytes(Pkcs7Key);
        aes.IV = Encoding.ASCII.GetBytes(Pkcs7Iv);
        using var encryptor = aes.CreateEncryptor();
        var encrypted = encryptor.TransformFinalBlock(Encoding.UTF8.GetBytes(userId), 0, userId.Length);
        return Convert.ToBase64String(encrypted).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static string GetMsgKey(string bduk, TimeProvider clock)
    {
        Span<byte> randomBytes = stackalloc byte[8];
        RandomNumberGenerator.Fill(randomBytes);
        var random = BitConverter.ToInt64(randomBytes);
        return $"{bduk}{clock.GetUtcNow().ToUnixTimeMilliseconds() * 1000}{random}";
    }
}
