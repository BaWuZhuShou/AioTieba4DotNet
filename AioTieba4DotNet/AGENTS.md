# 库维护指南

这里实现六个公开模块，共用一个客户端会话和操作调度器。

## 适用工作

修改构造、依赖注入、业务调用、协议映射或传输时，先从[公开入口](Clients/ITiebaClient.cs)和[对齐台账](../docs/related/parity.md)核对调用方约定与请求语义。

## 先读文件

- [直接构造](Clients/TiebaClient.cs)、[DI 注册](DependencyInjection.cs)与[工厂](Clients/TiebaClientFactory.cs)汇入 [TiebaClientComposition](Clients/TiebaClientComposition.cs)。沿 [Contracts](Contracts/) 中的模块接口到 [Modules](Modules/) 找参数和转发，再按模块名进入 [Protocols](Protocols/) 的 `Forums`、`Threads`、`Users`、`Admins`、`Messages` 或 `Client`。
- 查吧时，沿 [IForumModule](Contracts/IForumModule.cs) → [ForumModule](Modules/ForumModule.cs) → [ForumProtocol.GetForumAsync](Protocols/Forums/ForumProtocol.cs) → [GetForum](Api/GetForum/GetForum.cs) → [ForumMapper](Internal/Mapping/Models/Forums/ForumMapper.cs) 检查字段、返回值和吧缓存回填。
- 改私信时，沿 [IMessagesModule](Contracts/IMessagesModule.cs) → [MessagesModule](Modules/MessagesModule.cs) → [MessagesProtocol](Protocols/Messages/MessagesProtocol.cs) → [PrivateMessageFlow](Protocols/Messages/PrivateMessageFlow.cs) → [SendMsg](Api/SendMsg/SendMsg.cs) 查发送顺序。游标由 [MessageCursorStore](Protocols/Messages/MessageCursorStore.cs) 持有。消息读写、已读和推送解析归 `client.Messages`。`client.Client` 是[生命周期模块](Contracts/IClientModule.cs)，只管 WebSocket 预热、ZId 初始化与标识同步。

## 修改边界

- 每个客户端独立持有[会话](Session/)、吧缓存和消息游标。保留锁、成功回填顺序及同步 `Dispose()`，不释放外借资源。DI 命名处理器的 [Cookie 边界](../docs/guide/advanced.md#多账户策略)另行核对。
- 跨模块按需依赖 `IForumIdentityResolver`、`IForumCategoryResolver`、`IAdminForumLookup` 或 `IMessageUserQueries`。管理操作查吧 ID 未命中时，先准备认证再查询。见[查询行为测试](../AioTieba4DotNet.Tests.Governance/Behavior/Forums/ForumLookupBehaviorContractTests.cs)。
- [调度器](Transport/TiebaOperationDispatcher.cs)按能力检查认证与 TBS。保留调用方取消令牌，只在既有后台任务观察处归并预期取消。`Auto` 下优先 WebSocket 的操作仅在链路不可用且有 HTTP 路径时回退，取消和业务错误不触发回退。`WebSocketOnly` 不回退。[HTTP 重试](Transport/Http/TiebaHttpExecutionPolicy.cs)限已允许的读取，写入不补发。
- [Api](Api/) 内部请求复用传输、解析和响应释放逻辑，核对 `CommonReq`。转换留在 [Internal/Mapping](Internal/Mapping/)，相同语义复用 [Models](Models/) 中以属性公开的 DTO。共享代码限 C# 14，C# 15 仅用于确需区分的 `net11.0` 实现，无预览语法。

## 最小验证

先按[离线测试说明](../AioTieba4DotNet.Tests.Governance/README.md)跑对应行为组，例如 [MessageCursorTests](../AioTieba4DotNet.Tests.Governance/Behavior/Messages/MessageCursorTests.cs) 和 [PrivateMessageFlowTests](../AioTieba4DotNet.Tests.Governance/Behavior/Messages/PrivateMessageFlowTests.cs)。再构建双目标，运行完整 Governance 复核公开快照。用法变化同步[用户文档与技能示例](../docs/AGENTS.md)。

## 禁止事项

不暴露请求、传输或生成类型，不手改生成文件，协议修改走[生成器](../ProtoGenerator/AGENTS.md)。保留协议要求的兼容算法，确需抑制诊断时限定到相关方法并说明缘由。
