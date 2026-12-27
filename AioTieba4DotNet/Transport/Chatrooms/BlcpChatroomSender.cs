using System.Diagnostics.CodeAnalysis;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using AioTieba4DotNet.Models.Shared;
using AioTieba4DotNet.Session;
using Google.Protobuf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AioTieba4DotNet.Transport.Chatrooms;

internal sealed class BlcpChatroomSender
{
    private const string BlcpHost = "common.lcs.baidu.com";
    private const int BlcpPort = 443;
    internal const int ChatAppId = 10773430;
    internal const int ChatSdkVersion = 11250036;
    private const string ChatVersion = "12.68.1.0";
    private const string LcmSdkVersion = "3460016";
    private const string LoginFrom = "1008550l";
    private const string UserAgent = "okhttp/3.11.0";
    internal const string AndroidPlatform = "android";
    private const string LcmTokenHost = "pim.baidu.com";
    private static readonly Encoding Utf8 = new UTF8Encoding(false);

    private static readonly Uri LcmTokenEndpoint =
        new UriBuilder("https", LcmTokenHost, 443, "/rest/5.0/generate_lcm_token").Uri;

    public async Task<bool> SendMessageAsync(ChatroomSendRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var account = request.Account;
        var selfInfo = request.SelfInfo;
        var forumLevel = request.ForumLevel;

        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(selfInfo);
        ArgumentNullException.ThrowIfNull(forumLevel);

        if (string.IsNullOrWhiteSpace(account.SampleId))
            throw TiebaSessionAuthPolicy.CreateMissingSessionStateException(nameof(SendMessageAsync),
                nameof(Account.SampleId));

        using var tcpClient = new TcpClient(AddressFamily.InterNetwork);
        await tcpClient.ConnectAsync(BlcpHost, BlcpPort, cancellationToken);
        using var sslStream = new SslStream(tcpClient.GetStream(), false);
        await sslStream.AuthenticateAsClientAsync(BlcpHost, null,
            SslProtocols.Tls12 | SslProtocols.Tls13,
            true);

        var token = await GenerateLcmTokenAsync(account.CuidGalaxy2, cancellationToken);
        return await SendConnectedAsync(sslStream, request, token, cancellationToken);
    }

    internal async Task<bool> SendConnectedAsync(Stream stream, ChatroomSendRequest request, string token,
        CancellationToken cancellationToken)
    {
        await PerformHandshakeAsync(stream, request.Account, token, cancellationToken);
        var loginPayload = await PerformLoginAsync(stream, request.Account, request.SelfInfo, cancellationToken);
        return await SendChatroomPayloadAsync(stream, request, loginPayload, cancellationToken);
    }

    private async Task<string> GenerateLcmTokenAsync(string cuidGalaxy2, CancellationToken cancellationToken)
    {
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, LcmTokenEndpoint);
        request.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip");
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        request.Headers.TryAddWithoutValidation("Host", LcmTokenHost);

        var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var requestId = ts.ToString();
        var sign = ComputeMd5Hex($"{ChatAppId}{cuidGalaxy2}{AndroidPlatform}{ts}");
        var payload = new
        {
            app_id = ChatAppId.ToString(),
            app_version = ChatVersion,
            cuid = cuidGalaxy2,
            device_type = AndroidPlatform,
            manufacture = string.Empty,
            model_type = string.Empty,
            request_id = requestId,
            sdk_version = LcmSdkVersion,
            sign,
            ts,
            user_key = string.Empty
        };

        request.Content = new StringContent(JsonConvert.SerializeObject(payload), Utf8, "application/json");
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var json = JObject.Parse(body);
        return json["token"]?.Value<string>() ?? string.Empty;
    }

    private async Task PerformHandshakeAsync(Stream stream, Account account, string token,
        CancellationToken cancellationToken)
    {
        var correlationId = CreateCorrelationId();
        var rpcBody = BuildRpcBody(1, 1, correlationId, 1);
        var rpcData = new RpcData
        {
            LcmRequest = new LcmRequest
            {
                LogId = correlationId,
                Token = token,
                Common = new Common
                {
                    Cuid = account.CuidGalaxy2,
                    Device = AndroidPlatform,
                    AppId = ChatAppId.ToString(),
                    AppVersion = ChatVersion,
                    SdkVersion = LcmSdkVersion,
                    Network = "wifi"
                },
                Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                StartType = -1,
                ConnType = 1
            }
        };

        await ChatroomFrames.WriteAsync(stream, rpcBody, rpcData.ToByteArray(), cancellationToken);
        var (_, lcmBody) = await ChatroomFrames.ReadAsync(stream, cancellationToken);
        var rpcResponse = RpcData.Parser.ParseFrom(lcmBody);
        var lcmResponse = rpcResponse.LcmResponse;
        if (!string.Equals(lcmResponse.ErrorMsg, "success", StringComparison.OrdinalIgnoreCase) ||
            lcmResponse.ErrorCode != 0)
            throw new TiebaProtocolException("BLCP handshake failed.");
    }

    private async Task<LoginPayload> PerformLoginAsync(Stream stream, Account account, UserInfo selfInfo,
        CancellationToken cancellationToken)
    {
        var firstLogin = new
        {
            @params = new
            {
                appname = "tieba",
                sid = account.SampleId,
                ua = "900_1600_android_12.68.1.0_240",
                uid = EnuidCodec.Encode(account.CuidGalaxy2),
                cfrom = LoginFrom,
                from = LoginFrom,
                network = "1_-1",
                p_sv = "32",
                mps = string.Empty,
                mpv = "1",
                c3_aid = account.C3Aid ?? string.Empty,
                type_id = "0"
            },
            filter = new { aps = new { cpu_abi = "armeabi-v7a" }, command = new { step = "0" } }
        };

        await SendJsonRpcAsync(stream, 4, 1, firstLogin, cancellationToken, "errno");

        var clientIdentifier = JsonConvert.SerializeObject(new { zid = string.Empty, version_code = string.Empty });
        var secondLogin = new JObject
        {
            ["method"] = 50,
            ["appid"] = ChatAppId,
            ["device_id"] = $"android_{account.CuidGalaxy2}",
            ["account_type"] = 1,
            ["token"] = account.Bduss,
            ["version"] = 4,
            ["sdk_version"] = ChatSdkVersion,
            ["app_version"] = ChatVersion,
            ["app_open_type"] = 0,
            ["client_identifier"] = clientIdentifier,
            ["tail"] = 0,
            ["timeout"] = 10,
            ["cookie"] = string.Empty,
            ["device_info"] = JObject.FromObject(new
            {
                app_version = ChatVersion,
                os_version = "32",
                platform = "android",
                appid = ChatAppId.ToString(),
                from = LoginFrom,
                cfrom = LoginFrom
            }),
            ["rpc"] = "{\"rpc_retry_time\":0}",
            ["user_type"] = 0,
            ["client_logid"] = CreateCorrelationId()
        };

        var secondResponse = await SendJsonRpcAsync(stream, 2, 50, secondLogin, cancellationToken,
            "err_code");

        var triggerToken = secondResponse["trigger_id"] as JArray;
        return new LoginPayload(
            triggerToken?.First?.Value<long>() ?? 0,
            secondResponse["uk"]?.Value<long>() ?? selfInfo.Uk);
    }

    private async Task<bool> SendChatroomPayloadAsync(Stream stream, ChatroomSendRequest request,
        LoginPayload loginPayload, CancellationToken cancellationToken)
    {
        var requestData = ChatroomPayload.Build(request, loginPayload.TriggerId, loginPayload.Uk, TimeProvider.System);
        var response = await SendJsonRpcAsync(stream, 3, 185, requestData, cancellationToken, "err_code");
        return response["err_code"]?.Value<int>() == 0;
    }

    [SuppressMessage("Minor Code Smell",
        "S2325:Methods and properties that don't access instance data should be static",
        Justification =
            "This helper remains an instance method so existing transport tests can exercise it through the same reflection-based seam as the rest of the sender implementation.")]
    private async Task<JObject> SendJsonRpcAsync(Stream stream, long serviceId, long methodId, object payload,
        CancellationToken cancellationToken, string expectLcmErrorField)
    {
        var correlationId = CreateCorrelationId();
        var rpcBody = BuildRpcBody(serviceId, methodId, correlationId, 1);
        var json = payload is JObject jsonObject ? jsonObject : JObject.FromObject(payload);
        json["client_logid"] ??= correlationId;
        json["rpc"] ??= "{\"rpc_retry_time\":0}";

        await ChatroomFrames.WriteAsync(stream, rpcBody, Utf8.GetBytes(json.ToString(Formatting.None)), cancellationToken);
        var (rpcMeta, lcmBody) = await ChatroomFrames.ReadAsync(stream, cancellationToken);
        if (!string.Equals(rpcMeta.Response?.ErrorText, "success", StringComparison.OrdinalIgnoreCase) ||
            rpcMeta.Response?.ErrorCode > 0)
            throw new TiebaProtocolException($"BLCP RPC {serviceId}/{methodId} failed: {rpcMeta.Response?.ErrorText}");

        var response = JObject.Parse(Utf8.GetString(lcmBody));
        var errorToken = response[expectLcmErrorField];
        if (errorToken is not null && errorToken.Type != JTokenType.Null && errorToken.Value<int>() != 0)
            throw new TiebaProtocolException(
                $"BLCP payload {serviceId}/{methodId} failed with {expectLcmErrorField}={errorToken.Value<int>()}.");

        return response;
    }

    private static byte[] BuildRpcBody(long serviceId, long methodId, long correlationId, int needCommon)
    {
        var requestMeta = new RpcRequestMeta
        {
            ServiceId = serviceId, MethodId = methodId, LogId = correlationId, NeedCommon = needCommon
        };
        requestMeta.EventList.Add(new EventTimestamp
        {
            Event = "CLCPReqBegin", TimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        });

        var rpcMeta = new RpcMeta
        {
            Request = requestMeta, CorrelationId = correlationId, CompressType = 0, AcceptCompressType = 1
        };

        return rpcMeta.ToByteArray();
    }

    private static long CreateCorrelationId()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000;
    }

    [SuppressMessage("Security Hotspot", "S4790:Using weak hashing algorithms is security-sensitive",
        Justification =
            "The BLCP token bootstrap endpoint requires an MD5 request signature for protocol compatibility with the upstream mobile client.")]
    private static string ComputeMd5Hex(string text)
    {
        var bytes = MD5.HashData(Utf8.GetBytes(text));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private sealed record LoginPayload(long TriggerId, long Uk);
}

internal sealed record ChatroomMention(long UserId, string Name, string Portrait, int Position);

internal static class EnuidCodec
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false);

    private static readonly byte[] Alphabet =
        Utf8.GetBytes("qogjOuCRNkfil5p4SQ3LAmxGKZTdesvB6z_YPahMI9t80rJyHW1DEwFbc7nUVX2-");

    internal static string Encode(string cuidGalaxy2)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cuidGalaxy2);
        var source = Utf8.GetBytes(cuidGalaxy2);
        var working = new byte[(source.Length + 2) / 3 * 4 + 2];
        Buffer.BlockCopy(source, 0, working, 0, source.Length);
        var encodedLength = EncodeInPlace(working, source.Length, 0);
        return Utf8.GetString(working, 0, encodedLength - 1);
    }

    private static int EncodeInPlace(byte[] buffer, int inputLength, int mode)
    {
        if (inputLength == 0) return -1;

        var remainder = inputLength % 3;
        var blockCount = inputLength / 3;
        var prefixLength = 4 * blockCount;
        var table = BuildTable(mode, false);
        XorWords(table.State, buffer, inputLength);

        var temp = new byte[4];
        if (remainder > 0)
        {
            Buffer.BlockCopy(buffer, 3 * blockCount, temp, 0, remainder);
            EncodeTriplet(table.Map, temp, buffer, 3 * blockCount + blockCount);
        }

        var outputLength = remainder > 0 ? prefixLength + 4 : prefixLength;
        for (var i = 0; i < blockCount; i++)
        {
            var sourceIndex = 3 * (blockCount - 1 - i);
            var destinationIndex = prefixLength - 4 * (i + 1);
            EncodeTriplet(table.Map, buffer.AsSpan(sourceIndex, 3), buffer, destinationIndex);
        }

        buffer[outputLength] = (byte)(remainder + 65);
        buffer[outputLength + 1] = 0;
        return outputLength + 2;
    }

    private static (int[] State, byte[] Map) BuildTable(int mode, bool fillLookup)
    {
        var state = new int[49];
        var map = new byte[196];
        var offset = mode & 0x3F;
        var tailLength = 64 - offset;
        Buffer.BlockCopy(Alphabet, offset, map, 132, tailLength);
        Buffer.BlockCopy(Alphabet, 0, map, 132 + tailLength, offset);
        var rotated = (int)(((uint)mode << 27) | ((uint)mode >> 5));
        state[0] = unchecked(rotated ^ (758653732 << (rotated & 0xF)));

        if (fillLookup)
        {
            for (var i = 0; i < 128; i++)
                map[i + 4] = 64;

            for (var i = 0; i < 64; i++)
                map[map[i + 132] + 4] = (byte)i;
        }

        return (state, map);
    }

    private static void XorWords(int[] state, byte[] buffer, int length)
    {
        var seed = state[0];
        var wholeWords = length >> 2;
        for (var i = 0; i < wholeWords; i++)
        {
            var word = BitConverter.ToInt32(buffer, i * 4);
            word = unchecked(word ^ (int)(((uint)word >> 3) | ((uint)word << 29)));
            var bytes = BitConverter.GetBytes(word);
            Buffer.BlockCopy(bytes, 0, buffer, i * 4, 4);
        }

        if (wholeWords < (length + 3) >> 2)
        {
            var start = wholeWords * 4;
            var seedBytes = BitConverter.GetBytes(seed);
            for (var i = start; i < length; i++)
                buffer[i] ^= seedBytes[i - start];
        }
    }

    private static void EncodeTriplet(byte[] map, ReadOnlySpan<byte> input, byte[] destination, int destinationIndex)
    {
        var b0 = input[0];
        var b1 = input[1];
        var b2 = input[2];
        destination[destinationIndex] = map[132 + (b0 & 0x3F)];
        destination[destinationIndex + 1] = map[132 + (b1 & 0x3F)];
        destination[destinationIndex + 2] = map[132 + (b2 & 0x3F)];
        destination[destinationIndex + 3] = map[132 + (((b1 >> 6) * 4) | ((b0 >> 6) * 16) | (b2 >> 6))];
    }
}
