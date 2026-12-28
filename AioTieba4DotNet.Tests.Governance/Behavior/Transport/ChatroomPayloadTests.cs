#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Models.Forums;
using AioTieba4DotNet.Models.Shared;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport.Chatrooms;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SessionAccount = AioTieba4DotNet.Session.Account;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class ChatroomPayloadTests
{
    private const string KeyPrefix = "70CoaScwLzdn4da62ghZZQ1700000000000000";

    [TestMethod]
    [DataRow("a", "uqqSB")]
    [DataRow("abc", "uodmA")]
    [DataRow("abcd", "rpyjNqqSB")]
    [DataRow("abcde", "rpyjNoqAC")]
    [DataRow("贴吧", "w_gS7EOnA")]
    public void DeviceIdPreservesWholeGroupsAndTrailingUtf8Bytes(string device, string expected)
    {
        Assert.AreEqual(expected, EnuidCodec.Encode(device));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" \t")]
    public async Task BlankDeviceStopsBeforeFirstLogin(string device)
    {
        var request = CreateRequest(false, null, -1);
        request.Account.CuidGalaxy2 = device;
        using var stream = new ReplyStream(Handshake());

        var error = await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            new BlcpChatroomSender().SendConnectedAsync(stream, request, "fixture-token", default));

        Assert.AreEqual("cuidGalaxy2", error.ParamName);
        Assert.HasCount(1, stream.GetRequests());
    }

    [TestMethod]
    public void FirstLoginWritesEmptyStringForAbsentC3Aid()
    {
        var payload = BlcpChatroomSender.BuildFirstLogin("fixture-sample", "fixture-uid", null);
        var parameters = JObject.FromObject(payload)["params"]!;

        Assert.AreEqual("fixture-sample", parameters.Value<string>("sid"));
        Assert.AreEqual("fixture-uid", parameters.Value<string>("uid"));
        Assert.AreEqual(JTokenType.String, parameters["c3_aid"]!.Type);
        Assert.IsEmpty(parameters.Value<string>("c3_aid")!);
    }

    [TestMethod]
    public async Task UnsetC3AidUsesGeneratedDeviceIdentifierInFirstLogin()
    {
        var request = CreateRequest(false, null, -1);
        request.Account.C3Aid = null;
        request.Account.AndroidId = "0123456789abcdef";
        request.Account.Uuid = "01234567-89ab-cdef-0123-456789abcdef";
        using var stream = new ReplyStream(Handshake(), JsonReply("{}"), JsonReply("{}"),
            JsonReply("""{"err_code":0}"""));

        Assert.IsTrue(await new BlcpChatroomSender().SendConnectedAsync(stream, request, "fixture-token", default));

        var first = JObject.Parse(Encoding.UTF8.GetString(AssertRpc(stream.GetRequests()[1], 4, 1)));
        Assert.AreEqual("A00-T64VFESDE6LZSNXB2SF77Q2MOYAAVNHV-ZBXGQF4C",
            first.SelectToken("params.c3_aid")!.Value<string>());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void PlainMessageOmitsMentionsAndFallsBackToUserIdentity(bool nullMentions)
    {
        var request = CreateRequest(false, nullMentions ? null : [], -1);

        var actual = ChatroomPayload.Build(request, 45, 0, new FixtureClock());

        var text = JObject.Parse("""
            {
              "room_id":"37","type":"0","to_uid":"0","vip":"0","name":"普通","portrait":"head?t=1700000000",
              "content_type":"0","content_body":"{\"text\":\" 离线\\\"消息\\\"\\n\"}","src":"",
              "baidu_uk":"70CoaScwLzdn4da62ghZZQ","ext":""
            }
            """);
        var ext = JObject.Parse("""
            {
              "main_data":[
                {"text":{"short_enable":1,"short_length":5,"short_priority":1,"priority":1,
                         "str":"普通","suffix":"...","type":"1"},"type":1}
              ],
              "is_sys_msg":0,"version":"","portrait":"head?t=1700000000","robot_role":0,"role":0,"send_status":0,
              "from":"android","session_id":37,"type":1,"user_name":"普通","level":5,"forum_id":42,"content":{}
            }
            """);
        AssertPayload(actual, 53, """{"haotianjing":{"zid":""}}""", text, ext);
    }

    [TestMethod]
    public void RobotMessagePreservesVipFieldsAndDuplicateMentionsInOrder()
    {
        var request = CreateRequest(true, [new(9, "甲", "a", 0), new(9, "乙", "b", 1)], 10005);

        var actual = ChatroomPayload.Build(request, 45, 47, new FixtureClock());

        var text = JObject.Parse("""
            {
              "room_id":"37","type":"0","to_uid":"0","vip":"1","name":"会员","portrait":"head?t=1700000000",
              "content_type":"0","content_body":"{\"text\":\" 离线\\\"消息\\\"\\n\"}","src":"",
              "baidu_uk":"70CoaScwLzdn4da62ghZZQ","ext":"",
              "at_data":[
                {"at_type":"user","at_baidu_uk":"f-59evuHlz-smDN7bsDP0g","at_name":"甲","at_portrait":"a","position":"0"},
                {"at_type":"user","at_baidu_uk":"f-59evuHlz-smDN7bsDP0g","at_name":"乙","at_portrait":"b","position":"1"}
              ]
            }
            """);
        var ext = JObject.Parse("""
            {
              "main_data":[
                {"icon":{"height":75,"priority":2,
                  "schema":"https://tieba.baidu.com/mo/q/hybrid-business-vip/tbvip?customfullscreen=1&nonavigationbar=1",
                  "type":"1","url":"https://tieba-ares.cdn.bcebos.com/mis/2023-7/1689061482682/13afea50121d.png",
                  "width":75},"type":2},
                {"text":{"short_enable":1,"short_length":5,"short_priority":1,"priority":1,
                  "str":"会员","suffix":"...","type":"1",
                  "text_color":{"day":"CAM_X0301","night":"CAM_X0301","type":2}},"type":1}
              ],
              "is_sys_msg":0,"version":"","portrait":"head?t=1700000000","robot_role":0,"role":0,"send_status":0,
              "from":"android","session_id":37,"type":1,"user_name":"会员","level":5,"forum_id":42,
              "content":{"robot_params":{"scene":"tieba_group_chat","type":10005}}
            }
            """);
        AssertPayload(actual, 47, """{"haotianjing":{"zid":"fixture-zid"}}""", text, ext);
    }

    [TestMethod]
    public void PortraitLevelLinkMessageKeyAndEventReadTimeInOrder()
    {
        var actual = ChatroomPayload.Build(CreateRequest(false, null, -1), 45, 47, new FixtureClock(1));
        var content = JObject.Parse(actual.Value<string>("content")!);
        var text = JObject.Parse(content.Value<string>("text")!);
        var ext = JObject.Parse(text.Value<string>("ext")!);

        Assert.AreEqual("head?t=1700000000", text.Value<string>("portrait"));
        Assert.AreEqual("head?t=1700000000", ext.Value<string>("portrait"));
        Assert.EndsWith("head?t=1700000001", ext.SelectToken("main_data[2].icon.schema")!.Value<string>()!);
        Assert.StartsWith("70CoaScwLzdn4da62ghZZQ1700000002000000", actual.Value<string>("msg_key")!);
        Assert.AreEqual(1700000003000L, actual.SelectToken("event_list[2].timestamp_ms")!.Value<long>());
    }

    [TestMethod]
    [DataRow("{\"trigger_id\":[45,99],\"uk\":47}", 45L, 47L, "{\"err_code\":0}", true)]
    [DataRow("{\"trigger_id\":[],\"uk\":0}", 0L, 53L, "{\"err_code\":0}", true)]
    [DataRow("{}", 0L, 53L, "{}", false)]
    public async Task ConnectedSendPreservesHandshakeLoginOrderAndMapsLoginFields(
        string login, long originId, long uk, string response, bool success)
    {
        using var stream = new ReplyStream(Handshake(), JsonReply("""{"errno":null}"""),
            JsonReply(login), JsonReply(response));
        var request = CreateRequest(false, null, -1);

        var result = await new BlcpChatroomSender().SendConnectedAsync(stream, request, "fixture-token", default);

        Assert.AreEqual(success, result);
        var frames = stream.GetRequests();
        Assert.HasCount(4, frames);
        var handshake = RpcData.Parser.ParseFrom(AssertRpc(frames[0], 1, 1)).LcmRequest;
        Assert.AreEqual(frames[0].Meta.CorrelationId, handshake.LogId);
        Assert.AreEqual("fixture-token", handshake.Token);
        Assert.AreEqual("fixture-device", handshake.Common.Cuid);
        Assert.AreEqual("10773430", handshake.Common.AppId);
        Assert.AreEqual("android", handshake.Common.Device);
        Assert.AreEqual(-1, handshake.StartType);
        Assert.AreEqual(1, handshake.ConnType);

        var first = JObject.Parse(Encoding.UTF8.GetString(AssertRpc(frames[1], 4, 1)));
        Assert.AreEqual("fixture-sample", first.SelectToken("params.sid")!.Value<string>());
        Assert.AreEqual("fPbGnUeYkNNU9KPMRCqAC", first.SelectToken("params.uid")!.Value<string>());
        Assert.AreEqual("fixture-c3", first.SelectToken("params.c3_aid")!.Value<string>());
        Assert.AreEqual("tieba", first.SelectToken("params.appname")!.Value<string>());
        var second = JObject.Parse(Encoding.UTF8.GetString(AssertRpc(frames[2], 2, 50)));
        Assert.AreEqual(50, second.Value<int>("method"));
        Assert.AreEqual("android_fixture-device", second.Value<string>("device_id"));
        Assert.AreEqual(request.Account.Bduss, second.Value<string>("token"));

        var message = JObject.Parse(Encoding.UTF8.GetString(AssertRpc(frames[3], 3, 185)));
        Assert.AreEqual(185, message.Value<int>("method"));
        Assert.AreEqual(37L, message.Value<long>("mcast_id"));
        Assert.AreEqual(originId, message.Value<long>("origin_id"));
        Assert.AreEqual(uk, message.Value<long>("uk"));
        Assert.AreEqual(frames[3].Meta.CorrelationId, message.Value<long>("client_logid"));
        Assert.AreEqual("""{"rpc_retry_time":0}""", message.Value<string>("rpc"));
    }

    [TestMethod]
    [DataRow("failure", 0)]
    [DataRow("success", 1)]
    public async Task RejectedHandshakeStopsBeforeLogin(string message, int code)
    {
        using var stream = new ReplyStream(Handshake(message, code));

        await Assert.ThrowsExactlyAsync<TiebaProtocolException>(() =>
            new BlcpChatroomSender().SendConnectedAsync(stream, CreateRequest(false, null, -1), "fixture-token", default));

        Assert.HasCount(1, stream.GetRequests());
    }

    [TestMethod]
    [DataRow("{\"errno\":5}", "{}", 2, "errno=5")]
    [DataRow("{}", "{\"err_code\":6}", 3, "err_code=6")]
    public async Task RejectedLoginStopsBeforeSending(string first, string second, int count, string expected)
    {
        using var stream = new ReplyStream(Handshake(), JsonReply(first), JsonReply(second));

        var error = await Assert.ThrowsExactlyAsync<TiebaProtocolException>(() =>
            new BlcpChatroomSender().SendConnectedAsync(stream, CreateRequest(false, null, -1), "fixture-token", default));

        Assert.Contains(expected, error.Message);
        Assert.HasCount(count, stream.GetRequests());
    }

    [TestMethod]
    [DataRow(null, 0, "invalid", "RPC 3/185")]
    [DataRow("rejected", 0, "invalid", "RPC 3/185")]
    [DataRow("success", 1, "invalid", "RPC 3/185")]
    [DataRow("success", 0, "{\"err_code\":19}", "err_code=19")]
    public async Task SendRejectsRpcErrorsBeforeParsingAndDoesNotRetryPayloadErrors(
        string? message, int code, string response, string expected)
    {
        using var stream = new ReplyStream(Handshake(), JsonReply("{}"), JsonReply("{}"),
            JsonReply(response, message, code));

        var error = await Assert.ThrowsExactlyAsync<TiebaProtocolException>(() =>
            new BlcpChatroomSender().SendConnectedAsync(stream, CreateRequest(false, null, -1), "fixture-token", default));

        Assert.Contains(expected, error.Message);
        Assert.HasCount(4, stream.GetRequests());
    }

    [TestMethod]
    public async Task CancellationAfterFinalFlushStopsTheResponseReadWithoutResending()
    {
        using var caller = new CancellationTokenSource();
        using var stream = new ReplyStream(Handshake(), JsonReply("{}"), JsonReply("{}"),
            JsonReply("""{"err_code":0}"""));
        stream.OnLastFlush = caller.Cancel;

        var error = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            new BlcpChatroomSender().SendConnectedAsync(stream, CreateRequest(false, null, -1), "fixture-token",
                caller.Token));

        Assert.AreEqual(caller.Token, error.CancellationToken);
        Assert.HasCount(4, stream.GetRequests());
    }

    private static byte[] AssertRpc((RpcMeta Meta, byte[] Body) frame, long service, long method)
    {
        Assert.AreEqual(service, frame.Meta.Request.ServiceId);
        Assert.AreEqual(method, frame.Meta.Request.MethodId);
        Assert.AreEqual(frame.Meta.CorrelationId, frame.Meta.Request.LogId);
        Assert.AreEqual(1, frame.Meta.Request.NeedCommon);
        Assert.AreEqual(1, frame.Meta.AcceptCompressType);
        return frame.Body;
    }

    private static (RpcMeta, byte[]) Handshake(string message = "SuCcEsS", int code = 0)
    {
        var response = new RpcData { LcmResponse = new LcmResponse { ErrorMsg = message, ErrorCode = code } };
        return (new RpcMeta { CorrelationId = 7 }, response.ToByteArray());
    }

    private static (RpcMeta, byte[]) JsonReply(string json, string? message = "SUCCESS", int code = 0)
    {
        var meta = new RpcMeta { CorrelationId = 7 };
        if (message is not null)
            meta.Response = new RpcResponseMeta { ErrorText = message, ErrorCode = code };
        return (meta, Encoding.UTF8.GetBytes(json));
    }

    private sealed class ReplyStream(params (RpcMeta Meta, byte[] Body)[] responses) : MemoryStream
    {
        private readonly List<(RpcMeta Meta, byte[] Body)> _requests = [];
        private ReadOnlyMemory<byte> _remainingReply;
        internal Action? OnLastFlush { get; set; }

        public override async Task FlushAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.IsTrue(_remainingReply.IsEmpty, "上一帧回复尚未读完。");
            Assert.IsTrue(_requests.Count < responses.Length, "发送了预期之外的请求。");

            using var sent = new MemoryStream(ToArray());
            var request = await ChatroomFrames.ReadAsync(sent, cancellationToken);
            Assert.AreEqual(sent.Length, sent.Position, "每次刷新应恰好写入一帧请求。");
            SetLength(0);
            _requests.Add(request);

            var response = responses[_requests.Count - 1];
            using var frame = new MemoryStream();
            await ChatroomFrames.WriteAsync(frame, response.Meta.ToByteArray(), response.Body, cancellationToken);
            _remainingReply = frame.ToArray();
            if (_requests.Count == responses.Length)
                OnLastFlush?.Invoke();
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.IsFalse(_remainingReply.IsEmpty, $"第 {_requests.Count + 1} 帧请求尚未完整写入并刷新，不能预读回复。");
            var count = Math.Min(buffer.Length, _remainingReply.Length);
            _remainingReply[..count].CopyTo(buffer);
            _remainingReply = _remainingReply[count..];
            return ValueTask.FromResult(count);
        }

        internal List<(RpcMeta Meta, byte[] Body)> GetRequests()
        {
            Assert.AreEqual(0L, Length, "发送结束后仍有未刷新的请求数据。");
            return _requests;
        }
    }

    private static void AssertPayload(JObject actual, long uk, string safeExt, JObject text, JObject ext)
    {
        var icons = JArray.Parse("""
            [
              {"icon":{"height":15,"priority":5,
                "schema":"https://tieba.baidu.com/mo/q/hybrid-main-user/taskCenter?customfullscreen=1&nonavigationbar=1",
                "type":"3","url":"local://icon/icon_mask_level_usergrouth_8?type=webp","width":24},"type":2},
              {"icon":{"height":12,"priority":2,
                "schema":"https://tieba.baidu.com/mo/q/wise-bawu-core/forum-level?customfullscreen=1&forum_id=42&nonavigationbar=1&obj_locate=5&portrait=head?t=1700000000",
                "type":"4","url":"local://icon/icon_level_05?type=webp","width":16},"type":2}
            ]
            """);
        ((JArray)ext["main_data"]!).Merge(icons);
        text["ext"] = ext.ToString(Formatting.None);
        var content = new JObject { ["text"] = text.ToString(Formatting.None) };
        var expected = JObject.Parse("""
            {
              "method":185,"mcast_id":37,"role":3,"token":"","appid":10773430,"uk":0,"origin_id":45,
              "type":81,"app_safe_ext":"","content":"","msg_key":"","account_type":1,"sdk_version":11250036,
              "event_list":[
                {"event":"CClickSendBegin","timestamp_ms":0},
                {"event":"CSendBegin","timestamp_ms":0},
                {"event":"CIMSendBegin","timestamp_ms":1700000000000}
              ]
            }
            """);
        expected["token"] = new string('x', 192);
        expected["uk"] = uk;
        expected["app_safe_ext"] = safeExt;
        expected["content"] = content.ToString(Formatting.None);
        var key = actual.Value<string>("msg_key")!;
        Assert.StartsWith(KeyPrefix, key);
        Assert.IsTrue(long.TryParse(key.AsSpan(KeyPrefix.Length), out _));
        expected["msg_key"] = key;

        CollectionAssert.AreEqual(expected.Properties().Select(p => p.Name).ToArray(),
            actual.Properties().Select(p => p.Name).ToArray());
        Assert.IsTrue(JToken.DeepEquals(expected, actual));
        Assert.AreEqual(expected.ToString(Formatting.None), actual.ToString(Formatting.None));
    }

    private static ChatroomSendRequest CreateRequest(bool vip, IReadOnlyList<ChatroomMention>? mentions, int robot) =>
        new(new SessionAccount(new string('x', 192))
            {
                CuidGalaxy2 = "fixture-device", SampleId = "fixture-sample", C3Aid = "fixture-c3",
                ZId = vip ? "fixture-zid" : null
            },
            new UserInfo
            {
                UserId = 31, UserName = "普通", NickNameNew = vip ? "会员" : "", Portrait = "head",
                Uk = 53, IsVip = vip, GLevel = 8
            }, new ForumLevelInfo { UserLevel = 5 }, 37, 42, " 离线\"消息\"\n", mentions, robot);

    private sealed class FixtureClock(int stepSeconds = 0) : TimeProvider
    {
        private long _seconds = 1700000000;

        public override DateTimeOffset GetUtcNow()
        {
            var now = DateTimeOffset.FromUnixTimeSeconds(_seconds);
            _seconds += stepSeconds;
            return now;
        }
    }
}
