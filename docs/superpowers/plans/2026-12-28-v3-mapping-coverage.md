# v3 第四阶段 · 映射、模型与独立验收 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 用业务样本补齐映射和模型，完成干净源码下的两轮双 100% 复核。

**Architecture:** 按输入格式与业务域组织样本。用构造、映射、消费三端可观察结果核对冗余条件的等价性，最后逐源码核对分母。

**Tech Stack:** .NET SDK 11.0.101、C# 14/15、MSTest 4.5.3、Coverlet MSBuild 10.1.1、Bash。

**Spec:** [关闭契约与覆盖率设计](../specs/2026-12-28-v3-websocket-and-coverage-design.md)（已确认，提交 `a347bf8`）。

## Global Constraints

- 保留六个公开模块、双目标、签名、默认值和既有语义，仅修复设计指定的关闭故障。库共享源兼容 C# 14，测试及生成器使用 net11.0 和 C# 15。禁止预览、改快照、改生成文件、发布和推送。
- 只用合成输入、内存替身及有界本机回环，禁用外部请求与真实账号。不得关闭生产证书验证、引入只供测试命中的生产分支或用睡眠决定时序。
- 保持两个程序集全仓行、分支各 100% 的门槛和现有排除。每项以最新报告为准，记录实际分母与遗漏。未达标的全仓报告必须标失败。每项由新实施者和不同的审查者执行，主会话负责核验和按路径本地提交。

## Review Focus

1. 默认字符串与可缺失父消息必须区分，任务 1、6。
2. 混排碎片和未知枚举保持原始值，任务 2。
3. 图片截断与非法尺寸不应得到有效图像，任务 3。
4. 缺页和明确零值遵守旧区别，任务 4。
5. 单个录入错误或遗漏分支不能被百分比舍入掩盖，任务 9。

---

[一 · 关闭](./2026-12-28-v3-websocket-shutdown.md) · [二 · 运行时](./2026-12-28-v3-runtime-coverage.md) · [三 · 业务](./2026-12-28-v3-business-coverage.md) · [四 · 映射与终验](./2026-12-28-v3-mapping-coverage.md)

## 文件分工与验证

每项包含对应内部映射和公开模型的可观察属性、集合与转换。先阅读最新报告，明确第三阶段已经通过业务入口覆盖了什么。若仍有新增位置，按所属任务补齐并独立审查。最终记录只在本计划维护。

测试文件以 `AioTieba4DotNet.Tests.Governance/Behavior/` 为根。下列库和生成器路径指核对范围。只有经证据确认需要修正或等价简化时才改生产实现。测试片段中的变量来自同项夹具。每项先复查命中情况，再写断言。若既有行为测试首次即通过，在隔离副本对关键结果做一次可还原的反例验证，禁止提交变异。

在仓库根目录激活 SDK 后执行。每项的筛选至少命中一个测试且不得失败或跳过。按 [Governance 步骤](../../../AioTieba4DotNet.Tests.Governance/README.md#采集和复核覆盖率)串行复核同轮 XML 与 JSON。阶段结束还要全量运行、审查并记录剩余位置。

```bash
unset TIEBA_ONLINE_ENABLED TIEBA_COVERAGE_REPORT
G=AioTieba4DotNet.Tests.Governance
dotnet restore AioTieba4DotNet.sln --locked-mode
dotnet test "$G" -c Release --no-restore
```

主会话核对变更、测试结果和文件归属后，将本项实际变更的路径存入 Bash 数组 `files`，使用每项末尾的 `subject` 创建本地提交。独立审查按提交区间进行，修正另作提交并复审。审查通过后才完成该项，阶段末统一更新计划勾选和实测记录。

```bash
git add -- "${files[@]}" && git diff --cached --check -- "${files[@]}" &&
git commit -m "$subject" -- "${files[@]}" && git status --porcelain -uall
```

### Task 1: 共享类型、投票与登录

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/Mapping/Api/Login/UserInfoLoginMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Shared/UserInfoMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Shared/UserProtoMapping.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Shared/VoteInfoMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Shared/VoteOptionMapper.cs`、`AioTieba4DotNet/Models/Shared/Containers.cs`、`AioTieba4DotNet/Models/Shared/UserInfo.cs`、`AioTieba4DotNet/Models/Shared/VoteInfo.cs`、`AioTieba4DotNet/Models/Shared/VoteOption.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Mapping/SharedModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/UserInputTests.cs`。

**Interfaces:**
- Consumes: `VoteInfo? VoteInfoMapper.FromTbData(PollInfo? voteInfo)`、`Containers<T>(IEnumerable<T>? collection)`。
- Produces: 共享用户、列表、投票、登录映射的输入矩阵。

- [x] **1. EmptyPollHasNoVoteAndValidOptionsKeepOrder 比较无题、空题和多项投票**

```csharp
Assert.IsNull(VoteInfoMapper.FromTbData(new PollInfo()));
Assert.IsTrue(vote.IsMulti);
CollectionAssert.AreEqual(new[] { "甲", "乙" }, optionTexts);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 对照 protobuf 缺字段、空串、显式有效值和 JSON 空对象。校验显示名、相等性、哈希、登录载荷、投票格式和两种枚举器。用生成属性的约束及序列化往返证明手写层简化。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 锁定共享模型投票和登录映射'`

### Task 2: 内容与消息

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/Mapping/Models/Contents/FragImageMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragItemMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragVoiceMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Messages/WsNotifyMapper.cs`、`AioTieba4DotNet/Models/Contents/Content.cs`、`AioTieba4DotNet/Models/Contents/FragAt.cs`、`AioTieba4DotNet/Models/Contents/FragEmoji.cs`、`AioTieba4DotNet/Models/Contents/FragImage.cs`、`AioTieba4DotNet/Models/Contents/FragItem.cs`、`AioTieba4DotNet/Models/Contents/FragLink.cs`、`AioTieba4DotNet/Models/Contents/FragText.cs`、`AioTieba4DotNet/Models/Contents/FragTiebaPlus.cs`、`AioTieba4DotNet/Models/Contents/FragUnknown.cs`、`AioTieba4DotNet/Models/Contents/FragVideo.cs`、`AioTieba4DotNet/Models/Contents/FragVoice.cs`、`AioTieba4DotNet/Models/Messages/WsMessage.cs`、`AioTieba4DotNet/Models/Messages/WsMsgGroup.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Mapping/ContentModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/MessageModelTests.cs`。

**Interfaces:**
- Consumes: `WsNotify WsNotifyMapper.FromTbData(PushNotifyResIdl.Types.PusherMsg data)`、`Dictionary<string, object> FragText.ToDict()`。
- Produces: 覆盖片段导出、格式化、索引与消息未知值语义。

- [x] **1. UnknownMessageKeepsRawType 与 MixedContentKeepsOrdinal 核对原始值**

```csharp
Assert.AreEqual(99999, message.MsgType);
Assert.AreEqual(MsgType.Unknown, message.MsgTypeValue);
Assert.AreEqual("0", new FragText().ToDict()["type"]);
Assert.AreEqual(0L, malformedTime.CreateTime);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 逐类验证文本、提及、图片、视频、语音和未知碎片的字段与输出。保留既有分类与编号。对无调用的私有 SetFragsIndex 单独核查，记录入口、差分和删除依据。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 固定内容片段与消息类型的消费行为'`

### Task 3: 图片尺寸与编码边界

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumImageMapper.cs`、`AioTieba4DotNet/Models/Forums/ForumImage.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Mapping/ImageFormatTests.cs`。

**Interfaces:**
- Consumes: `ForumImage ToImage(byte[] data, string? contentType)`、`ForumImageBytes ToBytes(byte[] data, string? contentType)`。
- Produces: PNG、BMP、JPEG 的合成头部与公开 `IsEmpty` 断言。

- [x] **1. TruncatedHeadersAndInvalidDimensionsAreEmpty 校验字节和尺寸**

```csharp
Assert.IsTrue(truncated.IsEmpty);
Assert.IsTrue(new ForumImage { Data = [1], Width = 1, Height = 0 }.IsEmpty);
Assert.AreEqual(17, valid.Width);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping|FullyQualifiedName~ForumMediaTests"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 覆盖三种格式的大小写、短头、错误标记、段边界、正负和零尺寸、JPEG 不同 SOF 与无支持格式。核实返回 true 的宽高约束和 ParseFormat 输出集合，先差分再简化冗余判断，保留外部模型的防御检查。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 覆盖图片格式解析及无效尺寸'`

### Task 4: 贴吧、排行与分页

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/Mapping/Models/Forums/DislikeForumsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/ExactSearchesMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/FollowForumsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumDetailMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumStatisticsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/LastReplyersMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/MemberUsersMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/RankForumsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/RecomStatusMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/SelfFollowForumsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/SelfFollowForumsV1Mapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/SquareForumsMapper.cs`、`AioTieba4DotNet/Models/Forums/DislikeForum.cs`、`AioTieba4DotNet/Models/Forums/DislikeForums.cs`、`AioTieba4DotNet/Models/Forums/DislikeForumsPage.cs`、`AioTieba4DotNet/Models/Forums/ExactSearches.cs`、`AioTieba4DotNet/Models/Forums/FollowForum.cs`、`AioTieba4DotNet/Models/Forums/FollowForums.cs`、`AioTieba4DotNet/Models/Forums/Forum.cs`、`AioTieba4DotNet/Models/Forums/ForumDetail.cs`、`AioTieba4DotNet/Models/Forums/ForumStatistics.cs`、`AioTieba4DotNet/Models/Forums/LastReplyers.cs`、`AioTieba4DotNet/Models/Forums/MemberUsers.cs`、`AioTieba4DotNet/Models/Forums/RankForums.cs`、`AioTieba4DotNet/Models/Forums/RecomStatus.cs`、`AioTieba4DotNet/Models/Forums/RoomList.cs`、`AioTieba4DotNet/Models/Forums/SelfFollowForum.cs`、`AioTieba4DotNet/Models/Forums/SelfFollowForumV1.cs`、`AioTieba4DotNet/Models/Forums/SelfFollowForums.cs`、`AioTieba4DotNet/Models/Forums/SelfFollowForumsV1.cs`、`AioTieba4DotNet/Models/Forums/SelfFollowForumsV1Page.cs`、`AioTieba4DotNet/Models/Forums/SquareForums.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Mapping/ForumListingModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/ForumSearchModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/ForumRankingModelTests.cs`。

**Interfaces:**
- Consumes: `LastReplyers LastReplyersMapper.FromTbData(FrsPageResIdl4lp.Types.DataRes data)`、`ExactSearches ExactSearchesMapper.FromTbData(JObject data)`。
- Produces: 吧列表、搜索、分页、名称及统计样本。

- [x] **1. MissingPageDiffersFromZeroPage 固定可空比较的旧语义**

```csharp
Assert.IsTrue(missing.Page.HasMore);
Assert.IsTrue(missing.Page.HasPrevious);
Assert.IsFalse(explicitZero.Page.HasMore);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 覆盖无页、空页和实页、名称显示与头像归一、排名、统计字段不足、空搜索、关注列表版本差异、发帖人和回复人的身份。检查集合枚举与模型属性。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 覆盖贴吧搜索统计和分页模型'`

### Task 5: 吧务权限、申诉和日志

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/Mapping/Models/Admins/AdminHtmlParsing.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Admins/AppealsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuBlacklistUsersMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuInfoMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuPermMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuPostLogsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuUserLogsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Admins/BlocksMapper.cs`、`AioTieba4DotNet/Models/Admins/Appeals.cs`、`AioTieba4DotNet/Models/Admins/BawuBlacklistUsers.cs`、`AioTieba4DotNet/Models/Admins/BawuInfo.cs`、`AioTieba4DotNet/Models/Admins/BawuPostLogs.cs`、`AioTieba4DotNet/Models/Admins/BawuUserLogs.cs`、`AioTieba4DotNet/Models/Admins/Blocks.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Mapping/AdminLogModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/AdminRoleModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/AppealModelTests.cs`。

**Interfaces:**
- Consumes: `Appeals AppealsMapper.FromTbData(JObject data)`、`BawuInfo BawuInfoMapper.FromTbData(GetBawuInfoResIdl.Types.DataRes data)`。
- Produces: 合成 HTML、JSON 和 protobuf 三种来源互相独立。

- [x] **1. AppealDisplayUsesNicknameThenUser 与 IncompleteLogRowIsHandled 验证回退**

```csharp
Assert.AreEqual("昵称", new Appeal { NickName = "昵称", UserName = "账号" }.ShowName);
Assert.AreEqual("账号", new Appeal { UserName = "账号" }.ShowName);
Assert.AreEqual(0, emptyList.Count);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 核对缺列、HTML 实体、时间与标志位、角色与权限、重复角色、空名单、已封禁和申诉的兼容表示。分别检查 has_more 数字、布尔和缺失形式。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 覆盖吧务日志权限和申诉模型'`

### Task 6: 主题与恢复

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/Mapping/Models/Threads/CommentMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/CommentsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/ForumTMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/PageTMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/PostMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/PostsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverContentMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverInfoMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverPageMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverUserMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoversMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/ShareThreadMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/TabMapMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/ThreadMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/ThreadsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/UserInfoTMapper.cs`、`AioTieba4DotNet/Models/Threads/Comment.cs`、`AioTieba4DotNet/Models/Threads/Comments.cs`、`AioTieba4DotNet/Models/Threads/ForumT.cs`、`AioTieba4DotNet/Models/Threads/PageT.cs`、`AioTieba4DotNet/Models/Threads/Post.cs`、`AioTieba4DotNet/Models/Threads/Posts.cs`、`AioTieba4DotNet/Models/Threads/Recover.cs`、`AioTieba4DotNet/Models/Threads/RecoverInfo.cs`、`AioTieba4DotNet/Models/Threads/RecoverPage.cs`、`AioTieba4DotNet/Models/Threads/RecoverUser.cs`、`AioTieba4DotNet/Models/Threads/Recovers.cs`、`AioTieba4DotNet/Models/Threads/ShareThread.cs`、`AioTieba4DotNet/Models/Threads/TabMap.cs`、`AioTieba4DotNet/Models/Threads/Thread.cs`、`AioTieba4DotNet/Models/Threads/Threads.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Mapping/ThreadModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/RecoveryModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/CommentModelTests.cs`。

**Interfaces:**
- Consumes: `TabMap TabMapMapper.FromTbData(SearchPostForumResIdl.Types.DataRes? data)`、`RecoverInfo RecoverInfoMapper.FromTbData(JObject? data)`。
- Produces: 主题、帖子、评论、恢复与分区模型的可观察断言。

- [x] **1. AbsentParentDiffersFromEmptyTabsAndDuplicateNames 检查缺父消息、空列表和重复名**

```csharp
Assert.AreEqual(0, TabMapMapper.FromTbData(null).Count);
Assert.AreEqual(17, tabs["精华"]);
Assert.IsFalse(tabs.ContainsKey("其他"));
Assert.IsEmpty(RecoverInfoMapper.FromTbData(null).Text);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 覆盖楼层、评论有无、分享、分页、头像、分区字典的大小写与枚举、恢复贴正文与标题、作者、空输入。区分可缺失的父对象和生成只读集合。核查空值、边界与异常等价。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 补齐主题评论分区和回收站映射'`

### Task 7: 用户资料与等级

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/Mapping/Models/Users/UserForumInfoMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoGuInfoAppMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoGuInfoWebMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoJsonMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoPanelMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoPfMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoSelfInitMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoTUidMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoUfMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/VirtualImagePfMapper.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Mapping/UserProfileModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/UserForumModelTests.cs`。

**Interfaces:**
- Consumes: `UserForumInfo UserForumInfoMapper.FromTbData(JObject data)` 与资料入口的各个用户映射器。
- Produces: 资料来源独立的空值、等级、头像和回退断言。

- [x] **1. MissingForumParentAndExplicitFieldsMapIndependently 按缺父对象、空对象、完整对象和允许空值分组**

```csharp
Assert.IsFalse(empty.IsFollow);
Assert.IsTrue(full.IsFollow);
Assert.AreEqual(17, full.FollowDays);
Assert.AreEqual(3, full.SignDays);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 对比各来源资料和头像字段，逐个核查未命中的空值路径。保留 JSON 缺字段与显式空字段差别。只对已证明非空的生成属性作等价精简。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 区分用户资料来源与贴吧等级字段边界'`

### Task 8: 通知、用户列表与内容

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/Mapping/Models/Users/AtMessageMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/AtMessagesMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/BlacklistOldUsersMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/BlacklistUserMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/BlacklistUsersMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/HomepageMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/RankUsersMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/ReplyMessageMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/ReplyMessagesMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserThreadMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserThreadsMapper.cs`、`AioTieba4DotNet/Models/Users/AtMessage.cs`、`AioTieba4DotNet/Models/Users/AtMessages.cs`、`AioTieba4DotNet/Models/Users/Homepage.cs`、`AioTieba4DotNet/Models/Users/LoginResult.cs`、`AioTieba4DotNet/Models/Users/RankUser.cs`、`AioTieba4DotNet/Models/Users/RankUsers.cs`、`AioTieba4DotNet/Models/Users/ReplyMessage.cs`、`AioTieba4DotNet/Models/Users/ReplyMessages.cs`、`AioTieba4DotNet/Models/Users/UserPost.cs`、`AioTieba4DotNet/Models/Users/UserPostGroups.cs`、`AioTieba4DotNet/Models/Users/UserPosts.cs`、`AioTieba4DotNet/Models/Users/UserThread.cs`、`AioTieba4DotNet/Models/Users/UserThreads.cs`、`AioTieba4DotNet/Models/Users/VirtualImagePf.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Mapping/UserActivityModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/UserListModelTests.cs`。

**Interfaces:**
- Consumes: `RankUsers RankUsersMapper.FromHtml(string body)`、`ReplyMessages ReplyMessagesMapper.FromTbData(ReplyMeResIdl.Types.DataRes data)`。
- Produces: 排名、提及、回复、名单、个人内容和资料公开模型的余项全部核清。

- [x] **1. IncompleteRankRowsAreSkippedAndNamesDecoded 对比空表与多行数据**

```csharp
Assert.AreEqual(0, RankUsersMapper.FromHtml("").Count);
Assert.AreEqual(2, validUsers.Count);
Assert.AreEqual(1, filteredUsers.Count);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 用合法与不完整 HTML 比较行筛选和实体还原。验证通知内容、空分页、用户内容集合及派生属性和错误映射。汇总所有手写文件的剩余缺口，逐一回到归属任务。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 复核用户活动列表和排名输出'`

### Task 9: 两轮独立验收和证据

**Files:**
- 只读核对 `Directory.Build.targets`、`AioTieba4DotNet.Tests.Governance/Support/CoverageReport.cs`、`AioTieba4DotNet.Tests.Governance/README.md`。
- 新增或修改 `docs/superpowers/plans/2026-12-28-v3-mapping-coverage.md`。

**Interfaces:**
- Consumes: [仓库门槛](../../../Directory.Build.targets) 和 `CoverageReport.Read(Stream cobertura, Stream json)`，主会话提供最终源码提交及独立构建目录。
- Produces: 本计划新增「最终验收」一节，记录每轮提交、平台、分母、结果和差异。只提交验收文档。

- [x] **1. 核对原始命中数并用单个分支丢失的副本验证拒绝不一致**

```csharp
Assert.IsTrue(counts.Lines > 0 && counts.Branches > 0);
Assert.AreEqual(counts.Lines, counts.HitLines);
Assert.AreEqual(counts.Branches, counts.HitBranches);
```

- [x] **2. 核实起点。** 对每轮采集运行下列指定报告的命令。真实 XML 与 JSON 应通过，改坏副本必须失败。

- [x] **3. 完成本项行为验证。** 仅在被测副本或验证工具执行上述等值判断，不改生产和仓库门槛。复验下文清单。任何遗漏都要回归所属实现与审查，重新锁定代码提交再采集。

- [x] **4. 复验。** 同一筛选全通过，两轮行与分支各自的原始缺口均为零，两个门槛均退出 0，复核报告与源码一致。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='docs: 记录 WebSocket 修复与双百分百覆盖率验收'`

## 验收命令与判据

每轮都从同一确认过的提交开始。在一次性干净源码目录可由主会话先运行 `git archive HEAD | tar -x -C "$fresh"`，其中 `fresh` 为新建空目录。保存源码提交和产物哈希。以下两轮分别在工作树及独立干净目录各执行一次。VSTest 仅在本机运行。每轮顺序执行，任何测试失败、报告缺失或计数不符均中止该轮通过判定。

```bash
set -euo pipefail
unset TIEBA_ONLINE_ENABLED TIEBA_COVERAGE_REPORT
G=AioTieba4DotNet.Tests.Governance
S=AioTieba4DotNet.sln
mkdir -p artifacts
out=$(mktemp -d "$PWD/artifacts/acceptance.XXXXXXXX")
dotnet --version > "$out/sdk"
dotnet restore "$S" --locked-mode
for config in Debug Release; do
  dotnet test "$S" -c "$config" --no-restore --logger "trx;LogFileName=$(basename "$out")-$config.trx"
done
mkdir -m 700 "$out/runtime"
gate=0
XDG_RUNTIME_DIR="$out/runtime" dotnet test "$G" -c Release --no-build --no-restore \
  -p:CollectCoverage=true -p:CoverletOutputFormat=cobertura%2cjson \
  -p:CoverletOutput="$out/" > "$out/gate.log" 2>&1 || gate=$?
printf '%s\n' "$gate" > "$out/gate.exit"
test -s "$out/coverage.json" && test -s "$out/coverage.cobertura.xml"
TIEBA_COVERAGE_REPORT="$out/coverage.cobertura.xml" dotnet test "$G" -c Release --no-build \
  --filter 'FullyQualifiedName~CoverageReportTests' --logger 'console;verbosity=detailed'
python3 - "$out/coverage.cobertura.xml" <<'PY'
import sys, xml.etree.ElementTree as XML
root=XML.parse(sys.argv[1]).getroot()
for metric in ('lines', 'branches'):
    hits=int(root.attrib[metric+'-covered'])
    valid=int(root.attrib[metric+'-valid'])
    print(metric,hits,valid)
    if hits != valid or valid == 0:
        raise SystemExit(1)
PY
test "$gate" -eq 0
```

另外核对 TRX 中 Governance 无跳过且通过，Online 的默认 89 项均因开关关闭跳过。两个 TFM 的公开快照不变。按同次 PDB 逐一解释源清单及分母变化。比较两次原始命中和缺口，不能合并报告或只读百分比。

在单独的可写源码副本运行 `dotnet run --project ProtoGenerator -c Release --no-restore` 两次，对照 66 个生成文件的路径和哈希。用 `dotnet build AioTieba4DotNet.sln -c Release --no-restore --no-incremental -p:RunMaintenanceAnalysis=true` 核查新增诊断。`pnpm --dir docs run build` 成功后验收站内链接和内部文件排除。打包用下面命令检查双目标带符号包。

```bash
dotnet pack AioTieba4DotNet/AioTieba4DotNet.csproj -c Release --no-restore \
  -o "$out/packages" -p:Version=3.0.0-local
bash .github/scripts/validate-package-artifacts.sh "$out/packages" AioTieba4DotNet.3.0.0-local
```

## 最终验收

整审后的交付结果见[阶段整审修正](#阶段整审修正)。下列两轮记录整审前的源码与报告。

2026-12-28，源码 `d2711a5c9ce3277372672977cebec6489f29e13c`。**两轮独立采集均通过全仓行、分支各 100% 的门槛**。环境为 Ubuntu 26.04 x64、SDK 11.0.101、运行时 11.0.1、MSTest 4.5.3、Coverlet MSBuild 10.1.1。覆盖率仅对应 `net11.0` Release 离线宿主。

### 两轮独立结果

按[验收命令与判据](#验收命令与判据)串行锁定还原、验证解决方案，再分别采集。第一轮工作树无待提交改动，第二轮从同一提交导出到空目录，无旧构建产物。两份源码的 697 个构建输入摘要一致。每轮 Debug、Release 各有 1,188 项 Governance 通过、零失败、零跳过。Online 各 89 项均因开关关闭跳过。

| 轮次 | Release 插桩测试 | 同轮报告复核 | 命中行/总行 | 命中分支/总分支 | 门槛退出码 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 工作树 `receipt-work` | 1188/1188 | 40/40 | 8341/8341 | 2495/2495 | 0 |
| 干净归档 `receipt-clean` | 1188/1188 | 40/40 | 8341/8341 | 2495/2495 | 0 |

每轮直接比较命中数与正分母。两轮的测试名称、结果、PDB 位置及报告中的行和分支位置均一致。18 行、9 个分支的执行次数不同，两轮都大于零。没有合并报告或按显示百分比判定。

两轮各在副本中只将 `ProtocExecutor.FindBundledProtocPath` 第 31 行一个分支的 JSON 命中次数由 23 改为 0，XML 不变。`ChecksCollectedReportWhenSpecified` 均在该行报 `InvalidDataException`，39 项通过、1 项失败，退出 1。两对原始文件哈希均未变化。

### 手写源码与报告

每轮每种配置核对 6 份程序集与对应 PDB，覆盖 615 份受版本管理的 C# 源文件。库与生成器共 462 份，沿用[原排除规则](../../../Directory.Build.targets)排除 66 份生成代码。396 份手写源码中，35 份没有可执行序列点，包括 18 份接口、13 份枚举，以及全局引用、程序集特性、命令常量和空登录子类各一份。其余 361 份与两种报告逐文件对应。

| 每轮范围 | 文件 | 命中行/总行 | 命中分支/总分支 |
| --- | ---: | ---: | ---: |
| 库 · Api、Protocols、Modules | 121 | 3583/3583 | 630/630 |
| 库 · Internal/Mapping、Models | 177 | 2426/2426 | 1255/1255 |
| 库 · 其余手写代码 | 58 | 2198/2198 | 576/576 |
| 库小计 | 356 | 8207/8207 | 2461/2461 |
| ProtoGenerator | 5 | 134/134 | 34/34 |
| **全仓合计** | **361** | **8341/8341** | **2495/2495** |

报告中的行均落在同次 PDB 的序列点范围内。仅 `TiebaHttpRequestDescriptor.cs` 第 3 行的编译器生成记录复制构造器未单列。Cobertura 顶层计入、逐行明细省略的 22 个初始化分支，按[校验器](../../../AioTieba4DotNet.Tests.Governance/Support/CoverageReport.cs)核对同轮 JSON 中的类、方法、分支及同类持有该行的方法，全部命中。逐项核算后与 XML 顶层四个原始数相符，零遗漏。

### 从基线到第四阶段

前三阶段取各阶段整审修正后的源码回执。每行对应一次采集，Governance 列为通过数，各轮报告复核均为 40/40。测试通过与达到全仓门槛分别记录。

| 阶段或任务 | 被测提交 | Governance | 命中行/总行 | 命中分支/总分支 | 全仓门槛 |
| --- | --- | ---: | ---: | ---: | --- |
| [原始基线](../specs/2026-12-28-v3-websocket-and-coverage-design.md#覆盖率的起点和阶段) | `36fde8a` | 441 | 5034/8260 | 1147/2543 | 失败，退出 1 |
| [一 · 关闭](./2026-12-28-v3-websocket-shutdown.md#阶段整审修正) | `44d2b66` | 501 | 5252/8363 | 1233/2589 | 失败，退出 1 |
| [二 · 运行时](./2026-12-28-v3-runtime-coverage.md#阶段整审修正) | `17315a6` | 656 | 5603/8348 | 1379/2557 | 失败，退出 1 |
| [三 · 业务](./2026-12-28-v3-business-coverage.md#阶段整审修正) | `b89365c` | 921 | 7981/8348 | 2020/2557 | 失败，退出 1 |
| 1 · 共享类型、投票与登录 | `e934173` | 950 | 8025/8348 | 2049/2547 | 失败，退出 1 |
| 2 · 内容与消息 | `246cc46` | 979 | 8114/8345 | 2087/2545 | 失败，退出 1 |
| 3 · 图片尺寸与编码边界 | `261bc0c` | 1019 | 8155/8342 | 2146/2541 | 失败，退出 1 |
| 4 · 贴吧、排行与分页 | `0359b5a` | 1048 | 8179/8342 | 2229/2539 | 失败，退出 1 |
| 5 · 吧务权限、申诉和日志 | `2c04679` | 1113 | 8225/8342 | 2321/2539 | 失败，退出 1 |
| 6 · 主题与恢复 | `c45e6a8` | 1147 | 8326/8341 | 2429/2519 | 失败，退出 1 |
| 7 · 用户资料与等级 | `4b65a1c` | 1171 | 8327/8341 | 2469/2495 | 失败，退出 1 |
| 8 · 通知、用户列表与内容 | `d2711a5` | 1188 | 8341/8341 | 2495/2495 | 通过，退出 0 |

第一阶段为关闭和竞态保护增加 103 行、46 个分支。第二阶段经[运行时调整](./2026-12-28-v3-runtime-coverage.md#手写代码分母变化)及整审补强，净减 15 行、32 个分支，新增一份吧群连接选项源码。第三阶段只修改测试和说明，产品分母不变。第四阶段从 110 个文件缺 367 行、537 个分支开始，最终相对原始基线净增 81 行、净减 48 个分支。

保留第三阶段使用的库与生成器 `3b90c97`，仅换入 `d2711a5` 的测试。Debug、Release 各通过 1,188 项，报告复核 40/40，覆盖 8341/8348 行、2525/2557 分支，**门槛失败，退出 1**。在相同源码位置上，新测试补中 360 行、505 个分支，原命中均保留。余下 7 行、32 个分支位于下表 12 个文件。简化重复条件会同时移除已命中和未命中的出口，方法提取也会改变行位置，因此分母变化与旧缺口分开核算。

| 任务与位置 | 旧代码余缺（行/分支） | 分母净变化（行/分支） | 等价依据与保留行为 |
| --- | ---: | ---: | --- |
| 1 · UserInfoMapper | 0/5 | 0/−10 | 5 个生成字符串拒绝空引用，缺字段仍为空串。保留父消息缺失、头像处理与 JSON 规则 |
| 2 · Content、FragImage | 3/2 | −3/−2 | 私有 `SetFragsIndex` 无调用，模型中的正则字段只写不读。核对引用、反射、序列化与兼容承诺，保留映射器的实际索引和图片解析 |
| 3 · ForumImageMapper | 4/2 | −3/−4 | 解析只产生三种格式，解码成功已保证正宽高。合并分派与失败出口，保留未知格式异常、截断判定及公开模型的非法尺寸检查 |
| 4 · ForumStatisticsMapper | 0/1 | 0/−2 | 数组中的 JSON 空值是 `JValue`，枚举元素不会是空引用。保留缺组、缺字段、转换异常及顺序 |
| 6 · CommentMapper | 0/3 | −1/−6 | 每项至多产生一个片段，前缀类型已确定，首文本在两个视图中共享。提取分隔符处理，保留原始第二项 UID、当前区域性比较和后续下标 |
| 6 · TabMapMapper、ThreadMapper、UserInfoTMapper | 0/7 | 0/−14 | 生成集合已初始化，5 个生成字符串非空引用，主题已在入口判空。保留缺父消息、重名异常、等级缺省及分享原帖判据 |
| 7 · UserInfoGuInfoAppMapper、UserInfoPfMapper、UserInfoTUidMapper | 0/12 | 0/−24 | 三处各 4 个生成字符串均拒绝空引用。缺用户、空串、昵称与账号、头像和等级仍分别验证 |
| **合计** | **7/32** | **−7/−62** | 任务 5、8 仅补测试，含吧务 `perm` 编码 2 和 4 的独立验证 |

在两个目标上对照旧、新库，图片 22,874 组、评论 11,231 组、经六种映射处理的用户输入 256 组、分享 1,681 组、区域性 3,240 组、统计序列 704 组的对应输出一致。统计样本包括 512 组预期异常。区域性样本中有 535 组在 `CurrentCulture` 和 `Ordinal` 下判断不同，移除回复前缀后的分隔符 ` :` 仍按当前区域性比较。

### 关闭修复与回归边界

- 正常关闭会结算已发送的未决请求。底层响应关闭者取消时也完成清理，最后向关闭者传播原取消令牌。单一所有者停止登记，按底层关闭、监听、心跳顺序收集故障，再结算请求、结束推送、尝试释放一次。保留先到的回复、个人取消和独立故障顺序。无其他故障时，未取消的在途请求收到连接丢失，推送可读完缓冲。已发送的请求在 `Auto` 和 `WebSocketOnly` 下均不重放、不回退 HTTP。撤去两项修复的独立反例各检出两项回归。
- 受控竞态之外，WebSocket、会话与调度筛选在 Debug、Release 下各用 1、8、2 个逻辑处理器搭配上海、纽约、奥克兰时区复验，六轮各 218/218。完整离线运行的 IP 连接跟踪只见本机回环。未验证真实服务，也不承诺强制中断忽略取消的底层任务。
- `net10.0`、`net11.0` 均构建通过，公开元数据与同一固定快照相符。另用 .NET 10 宿主复验库行为 1012/1012，未计入覆盖率。`3.0.0-local` 主包与符号包校验通过，双目标消费验证程序集、PDB、直接构造、DI、工厂和六个模块。未发布。
- 独立副本两次生成的 66 份文件路径与哈希均与原始清单相同。重定向构建输出后 Governance 1188/1188，常规和重定向两种布局均核实本地工具正常与错误退出、临时输入输出清理。
- 维护分析按项目和目标计 404 条既有诊断，较原始 411 条减少 7 条，较第三阶段减少 2 条，新增 0 条。文档站构建 19 页，820 个站内链接、310 个锚点，坏链 0，未包含维护指南、内部计划和设计。

### 本地证据

两轮各另存 28 份 DLL/PDB，打包后复核文件和日志摘要未变。预验收后，带版本号打包曾重建预验收干净目录中的 4 个输出文件，故未采用该组回执。复验时请将打包命令放在第三份独立归档执行。原始报告、日志、TRX、反例副本和构建产物仅本地留存。

| 轮次及报告目录（相对各自源码根） | 文件 | SHA-256 |
| --- | --- | --- |
| `artifacts/coverage-receipt-work.EiExCJh1/` | `coverage.cobertura.xml` | `4985c626c78997beb628329a8237d9d24bf2448da5d6be37d456eb08fc3c34fa` |
| 同上 | `coverage.json` | `ce558c3e85af611b570e696244bab8a188fa6913bfc587349e01095eb4a6f2de` |
| `artifacts/coverage-receipt-clean.zZ9oe8fu/` | `coverage.cobertura.xml` | `1e9ef6169ae59f89b5994e22edf45b3d1935d344ec7a185df9f3f65eb997a201` |
| 同上 | `coverage.json` | `0c4ab1ca0892b8ffdc274845e629390dae6eff2f6ddaa891abf37c440959fa9f` |

## 阶段整审修正

2026-12-28，整审后的被测提交为 `6f85bd9d0c9aaf587e5b13e17975ce08f46e434e`。整审提出三项重要问题和两项小问题。本轮只改四份测试和两处说明，产品代码、公开快照、测试筛选、覆盖率门槛和排除规则保持不变。

### 断言能否识别错误

用与 `4efccee` 整审前完全相同的九个补丁逐个构建隔离副本。每次只引入一个错误，运行当时的全部 Governance。整审前八个错误未检出，一个由原有契约检出。补强后九个错误均被检出。映射组和推送组分别还原后，各通过 1,189 项。

| 验证对象 | 故意引入的错误 | 补强后的判据 |
| --- | --- | --- |
| [推送独立取消](../../../AioTieba4DotNet.Tests.Governance/Behavior/Transport/WebSocketShutdownTests.cs) | 引擎或路由器丢失读取者的取消令牌，共两例 | 单独取消推送时保留原令牌，请求仍等待且连接未关闭。随后正常关闭，请求收到连接丢失，发送、关闭和释放各一次。两个错误版本均由独立的 10 秒超时检出 |
| [吧务资料和顺序](../../../AioTieba4DotNet.Tests.Governance/Behavior/Mapping/AdminRoleModelTests.cs) | 按 ID 排序，跨角色复用同 ID 的资料，只在全员列表复用，或只交换全员列表中的同 ID 成员，共四例 | 非单调 ID 和不同资料的字面期望同时约束两个角色及全员列表 |
| [混排图片](../../../AioTieba4DotNet.Tests.Governance/Behavior/Mapping/ContentModelTests.cs) | 附件图误用正文图哈希 | 两张图的合法文件名和哈希各不相同，同时核对两个视图及导出结果 |
| [回复者昵称](../../../AioTieba4DotNet.Tests.Governance/Behavior/Mapping/UserInputTests.cs) | 只写旧昵称，或同时写入新旧昵称，共两例 | 分别核对新昵称、空的旧昵称和展示名。只写旧昵称时同时触发原有契约和本组断言 |

两份计划统一使用协议中的 `perm` 编码。编码 2、4 分别映射到 `RecoverAppeal`、`Unblock`，对应的 C# 枚举标志值为 8、1。

### 交付源码的两轮结果

同一提交的工作树和干净归档分别还原、构建及采集。每轮 Debug、Release 各通过 1,189 项离线测试，89 项 Online 均按开关跳过。两轮 697 个构建输入摘要相同，原始报告分别判定。

| 轮次 | Release 插桩测试 | 同轮报告复核 | 命中行/总行 | 命中分支/总分支 | 门槛退出码 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 工作树 `fixed-work` | 1189/1189 | 40/40 | 8341/8341 | 2495/2495 | 0 |
| 干净归档 `fixed-clean` | 1189/1189 | 40/40 | 8341/8341 | 2495/2495 | 0 |

两轮 361 份手写源码均与同轮 PDB 对应。两轮测试名称、结果、行和分支位置相同，仅 17 行、9 个分支的正命中次数不同。两轮各在副本中将一条 JSON 分支命中数改成零，均由校验器在 `ProtocExecutor.FindBundledProtocPath` 第 31 行拒绝。原始报告哈希未变。

只换入 `6f85bd9` 的测试，保留 `3b90c97` 的产品代码，Debug、Release 各通过 1,189 项。覆盖率仍为 8341/8348 行、2525/2557 分支，门槛失败，退出 1。与[原分母核算](#从基线到第四阶段)一致，测试独立补中 360 行、505 个分支，旧代码余缺仍为 7 行、32 个分支。

WebSocket、会话和调度在 Debug、Release 下各按上文三组处理器数与时区复测，六轮各 219/219。业务与映射三轮各 541/541。完整 Governance 的 IP 连接跟踪只见本机回环。独立 .NET 10 宿主通过 1013/1013，重定向构建输出后通过 1189/1189。前述双目标映射对照、两次生成及本地包消费均复验通过。两轮分别保留的 28 份 DLL/PDB 在独立打包后哈希未变。维护分析仍为 404 条既有诊断，新增 0 条。

| 轮次及报告目录（相对各自源码根） | 文件 | SHA-256 |
| --- | --- | --- |
| `artifacts/coverage-fixed-work.B0HlMZWg/` | `coverage.cobertura.xml` | `6f118c8d5f0ebc1e7dc907cd8558710d9f7c9461a176a7f4d3d9e9e73cc59c57` |
| 同上 | `coverage.json` | `8ab9aa48e847fe2c9befd029ed69e424f04d3444d957f338b85d012a68cce86a` |
| `artifacts/coverage-fixed-clean.qB3izGrh/` | `coverage.cobertura.xml` | `e41a8257b4ccc53cc52a0db4270fab5a0d65d0d3c19a21f6e86e9a5d217e0205` |
| 同上 | `coverage.json` | `0ac2c7c9b4a5cfd3733ad9eaa90fad35e8dd0f9064eb9b332d0c7430fa939609` |
