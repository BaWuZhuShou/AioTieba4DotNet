# 排障

这页按现象、原因、处理方式整理。先找最接近你的症状，不需要从头读完。

本页示例会直接写成“你的吧名”“你的 BDUSS”这类示意值，阅读时按自己的实际参数替换即可。

## 创建客户端就报配置错误

### 常见表现

- `TiebaConfigurationException`
- DI 解析 `ITiebaClient` 时立即失败

### 常见原因

- 只提供了 `Stoken`，没有 `Bduss`
- `RequestTimeout` 或 `MaxReadRetryAttempts` 配置非法
- 配置源里键名拼错，导致实际读到的是空值

### 建议处理

1. 先确认 `Bduss` 和 `Stoken` 是否都来自同一个账号
2. 在 DI 模式下，确认 `Tieba:Bduss` 和 `Tieba:Stoken` 这两个配置键存在
3. 把超时和重试配置先恢复成默认值，再逐步收紧

## 访客模式调用写接口直接失败

### 常见表现

- `TiebaAuthenticationException`
- 调用 `SignAsync(...)`、`SendMessageAsync(...)`、`SetProfileAsync(...)` 时在本地就失败

### 原因

这是当前客户端的行为。缺少必需凭据时，客户端会在本地直接失败，而不是把请求发出去再等一个不稳定的服务端错误形状。

### 建议处理

- 只读操作继续用访客客户端
- 写操作改用 `new TiebaClient("你的 BDUSS", "你的 STOKEN")`
- 如果是宿主应用，确认 DI 读取到了真实配置值

## 明明有凭据，但服务端还是拒绝

### 常见表现

- `TieBaServerException`
- 错误码看起来像吧不存在、无权限或请先登录

### 说明

这通常不是客户端构造问题，而是服务端业务条件不满足。例如:

- 目标贴吧或帖子不存在
- 当前账号没有吧务权限
- 目标接口对环境、账号状态或时间窗口有额外要求

### 建议处理

1. 先检查目标 `fname`、`fid`、`tid`、`pid` 是否正确
2. 如果是后台管理或消息写操作，确认当前账号具备权限
3. 对状态型接口，准备安全夹具，不要把真实线上目标写死在示例代码里

## 想读消息，但 `Client` 模块里找不到消息 API

### 原因

这是当前公开边界。`client.Client` 现在只保留生命周期能力，消息读写统一在 `client.Messages`。

### 正确入口

- `client.Messages.GetAtsAsync()`
- `client.Messages.GetRepliesAsync()`
- `client.Messages.GetGroupMessagesAsync(...)`
- `client.Messages.SendMessageAsync(...)`
- `client.Messages.SendChatroomMessageAsync(...)`
- `client.Messages.SetMessageReadAsync(...)`
- `client.Messages.ParsePushNotifications(...)`

### 生命周期相关入口

- `client.Client.InitWebSocketAsync()`
- `client.Client.InitZIdAsync()`
- `client.Client.SyncAsync()`

> 模块边界
> - 消息业务 API 去 `client.Messages` 找。
> - 连接预热、标识初始化和同步 helper 去 `client.Client` 找。

## 想读取 `@` 或回复消息，但不知道该用哪个模块

直接使用 `client.Messages.GetAtsAsync(...)` 和 `client.Messages.GetRepliesAsync(...)`。消息读取属于 `Messages`，不属于 `Users` 或 `Client`。

## 想强制不用 WebSocket

把 `TiebaOptions.TransportMode` 设成 `TiebaTransportMode.Http` 即可。

```csharp
using AioTieba4DotNet;
using AioTieba4DotNet.Contracts;

using var client = new TiebaClient(new TiebaOptions
{
    Bduss = "你的 BDUSS",
    Stoken = "你的 STOKEN",
    TransportMode = TiebaTransportMode.Http
});
```

如果你的目标相反，是想确认支持 WebSocket 的调用绝不会回退到 HTTP，就把 `TiebaOptions.TransportMode` 设成 `TiebaTransportMode.WebSocketOnly`。这样这类调用在链路不可用时会直接抛出 transport 相关异常，而不是悄悄改走 HTTP；没有 WebSocket 路径的 API 仍然按它本来支持的传输执行。

## 想提前建立 WebSocket 连接

调用 `client.Client.InitWebSocketAsync()`。如果你的目标只是普通只读论坛查询，一般不用这么做。它更适合消息组或连接敏感场景，而且不会改变消息 API 仍然归属 `client.Messages` 这一点。

如果多个调用同时预热，释放客户端后，排队的调用会在当前连接尝试结束后收到 `ObjectDisposedException`，已自行取消的调用仍报告取消。请检查客户端的 `using` 作用域是否覆盖了预热和后续操作。需要重新连接时，请新建客户端。

## WebSocket 请求已发出，等回复时连接关闭

连接正常关闭或底层响应关闭取消，且没有其他独立故障时，仍待回复的调用会收到连接丢失异常，可以用 `TiebaTransportException` 捕获。已由调用方取消的请求仍报告自己的取消。

关闭期间发生的独立后台故障按原有异常规则传播。例如，关闭被取消时，如果监听和心跳又各自失败，仍待回复的调用和推送读取都会收到 `AggregateException`。处理这类故障时，请保留完整异常以便核对各项原因。

请求一旦发出，`Auto` 和 `WebSocketOnly` 都不会自动重发。服务端可能已经执行了写入。发送消息、修改状态等操作应先查询目标状态或核实回执，再决定是否需要再次提交。

双传输操作在业务请求发出前遇到连接不可用，`Auto` 可改走 HTTP。如果决定是否回退时客户端已停止接受预热，调用会保留原异常。请勿依赖 `Dispose()` 撤回已选定或正在执行的请求。详见[关闭与在途请求台账](../related/parity.md#websocket-关闭与在途请求)。

## 从 v2 升级后找不到入口

先对照下面这组变化。

- `Messages` 现在负责消息读取、私信、吧群消息、已读状态和推送通知解析
- `Admins` 现在负责吧务和后台管理操作
- `Client` 只保留生命周期方法
- 检查应用项目的 `TargetFramework`，v3 支持 `net10.0` 和 `net11.0`

## 文档路径改了之后，应该从哪里继续找

文档现在按三类入口组织。

1. `/how-to/*`，面向直接任务操作
2. `/reference/modules`，面向完整公开 API 查询
3. `/guide/advanced` 与 `/guide/troubleshooting`，面向设计解释和问题排查

## 下一步

- 想直接完成消息任务，继续看 [消息相关](/how-to/messages)
- 想直接完成吧务团队、权限、封禁或申诉处理任务，继续看 [吧务相关](/how-to/admins)
- 想确认六个模块和根客户端入口，继续看 [API 参考](/reference/modules)
- 想理解传输和生命周期设计，继续看 [进阶](/guide/advanced)
