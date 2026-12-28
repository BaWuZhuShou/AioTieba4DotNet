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

- [ ] **1. EmptyPollHasNoVoteAndValidOptionsKeepOrder 比较无题、空题和多项投票**

```csharp
Assert.IsNull(VoteInfoMapper.FromTbData(new PollInfo()));
Assert.IsTrue(vote.IsMulti);
CollectionAssert.AreEqual(new[] { "甲", "乙" }, optionTexts);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 对照 protobuf 缺字段、空串、显式有效值和 JSON 空对象。校验显示名、相等性、哈希、登录载荷、投票格式和两种枚举器。用生成属性的约束及序列化往返证明手写层简化。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 锁定共享模型投票和登录映射'`

### Task 2: 内容与消息

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/Mapping/Models/Contents/FragImageMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragItemMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragVoiceMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Messages/WsNotifyMapper.cs`、`AioTieba4DotNet/Models/Contents/Content.cs`、`AioTieba4DotNet/Models/Contents/FragAt.cs`、`AioTieba4DotNet/Models/Contents/FragEmoji.cs`、`AioTieba4DotNet/Models/Contents/FragImage.cs`、`AioTieba4DotNet/Models/Contents/FragItem.cs`、`AioTieba4DotNet/Models/Contents/FragLink.cs`、`AioTieba4DotNet/Models/Contents/FragText.cs`、`AioTieba4DotNet/Models/Contents/FragTiebaPlus.cs`、`AioTieba4DotNet/Models/Contents/FragUnknown.cs`、`AioTieba4DotNet/Models/Contents/FragVideo.cs`、`AioTieba4DotNet/Models/Contents/FragVoice.cs`、`AioTieba4DotNet/Models/Messages/WsMessage.cs`、`AioTieba4DotNet/Models/Messages/WsMsgGroup.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Mapping/ContentModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/MessageModelTests.cs`。

**Interfaces:**
- Consumes: `WsNotify WsNotifyMapper.FromTbData(PushNotifyResIdl.Types.PusherMsg data)`、`Dictionary<string, object> FragText.ToDict()`。
- Produces: 覆盖片段导出、格式化、索引与消息未知值语义。

- [ ] **1. UnknownMessageKeepsRawType 与 MixedContentKeepsOrdinal 核对原始值**

```csharp
Assert.AreEqual(99999, message.MsgType);
Assert.AreEqual(MsgType.Unknown, message.MsgTypeValue);
Assert.AreEqual("0", new FragText().ToDict()["type"]);
Assert.AreEqual(0L, malformedTime.CreateTime);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 逐类验证文本、提及、图片、视频、语音和未知碎片的字段与输出。保留既有分类与编号。对无调用的私有 SetFragsIndex 单独核查，记录入口、差分和删除依据。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 固定内容片段与消息类型的消费行为'`

### Task 3: 图片尺寸与编码边界

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumImageMapper.cs`、`AioTieba4DotNet/Models/Forums/ForumImage.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Mapping/ImageFormatTests.cs`。

**Interfaces:**
- Consumes: `ForumImage ToImage(byte[] data, string? contentType)`、`ForumImageBytes ToBytes(byte[] data, string? contentType)`。
- Produces: PNG、BMP、JPEG 的合成头部与公开 `IsEmpty` 断言。

- [ ] **1. TruncatedHeadersAndInvalidDimensionsAreEmpty 校验字节和尺寸**

```csharp
Assert.IsTrue(truncated.IsEmpty);
Assert.IsTrue(new ForumImage { Data = [1], Width = 1, Height = 0 }.IsEmpty);
Assert.AreEqual(17, valid.Width);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping|FullyQualifiedName~ForumMediaTests"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 覆盖三种格式的大小写、短头、错误标记、段边界、正负和零尺寸、JPEG 不同 SOF 与无支持格式。核实返回 true 的宽高约束和 ParseFormat 输出集合，先差分再简化冗余判断，保留外部模型的防御检查。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 覆盖图片格式解析及无效尺寸'`

### Task 4: 贴吧、排行与分页

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/Mapping/Models/Forums/DislikeForumsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/ExactSearchesMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/FollowForumsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumDetailMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumStatisticsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/LastReplyersMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/MemberUsersMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/RankForumsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/RecomStatusMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/SelfFollowForumsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/SelfFollowForumsV1Mapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Forums/SquareForumsMapper.cs`、`AioTieba4DotNet/Models/Forums/DislikeForum.cs`、`AioTieba4DotNet/Models/Forums/DislikeForums.cs`、`AioTieba4DotNet/Models/Forums/DislikeForumsPage.cs`、`AioTieba4DotNet/Models/Forums/ExactSearches.cs`、`AioTieba4DotNet/Models/Forums/FollowForum.cs`、`AioTieba4DotNet/Models/Forums/FollowForums.cs`、`AioTieba4DotNet/Models/Forums/Forum.cs`、`AioTieba4DotNet/Models/Forums/ForumDetail.cs`、`AioTieba4DotNet/Models/Forums/ForumStatistics.cs`、`AioTieba4DotNet/Models/Forums/LastReplyers.cs`、`AioTieba4DotNet/Models/Forums/MemberUsers.cs`、`AioTieba4DotNet/Models/Forums/RankForums.cs`、`AioTieba4DotNet/Models/Forums/RecomStatus.cs`、`AioTieba4DotNet/Models/Forums/RoomList.cs`、`AioTieba4DotNet/Models/Forums/SelfFollowForum.cs`、`AioTieba4DotNet/Models/Forums/SelfFollowForumV1.cs`、`AioTieba4DotNet/Models/Forums/SelfFollowForums.cs`、`AioTieba4DotNet/Models/Forums/SelfFollowForumsV1.cs`、`AioTieba4DotNet/Models/Forums/SelfFollowForumsV1Page.cs`、`AioTieba4DotNet/Models/Forums/SquareForums.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Mapping/ForumListingModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/ForumSearchModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/ForumRankingModelTests.cs`。

**Interfaces:**
- Consumes: `LastReplyers LastReplyersMapper.FromTbData(FrsPageResIdl4lp.Types.DataRes data)`、`ExactSearches ExactSearchesMapper.FromTbData(JObject data)`。
- Produces: 吧列表、搜索、分页、名称及统计样本。

- [ ] **1. MissingPageDiffersFromZeroPage 固定可空比较的旧语义**

```csharp
Assert.IsTrue(missing.Page.HasMore);
Assert.IsTrue(missing.Page.HasPrevious);
Assert.IsFalse(explicitZero.Page.HasMore);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 覆盖无页、空页和实页、名称显示与头像归一、排名、统计字段不足、空搜索、关注列表版本差异、发帖人和回复人的身份。检查集合枚举与模型属性。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 覆盖贴吧搜索统计和分页模型'`

### Task 5: 吧务权限、申诉和日志

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/Mapping/Models/Admins/AdminHtmlParsing.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Admins/AppealsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuBlacklistUsersMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuInfoMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuPermMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuPostLogsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuUserLogsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Admins/BlocksMapper.cs`、`AioTieba4DotNet/Models/Admins/Appeals.cs`、`AioTieba4DotNet/Models/Admins/BawuBlacklistUsers.cs`、`AioTieba4DotNet/Models/Admins/BawuInfo.cs`、`AioTieba4DotNet/Models/Admins/BawuPostLogs.cs`、`AioTieba4DotNet/Models/Admins/BawuUserLogs.cs`、`AioTieba4DotNet/Models/Admins/Blocks.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Mapping/AdminLogModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/AdminRoleModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/AppealModelTests.cs`。

**Interfaces:**
- Consumes: `Appeals AppealsMapper.FromTbData(JObject data)`、`BawuInfo BawuInfoMapper.FromTbData(GetBawuInfoResIdl.Types.DataRes data)`。
- Produces: 合成 HTML、JSON 和 protobuf 三种来源互相独立。

- [ ] **1. AppealDisplayUsesNicknameThenUser 与 IncompleteLogRowIsHandled 验证回退**

```csharp
Assert.AreEqual("昵称", new Appeal { NickName = "昵称", UserName = "账号" }.ShowName);
Assert.AreEqual("账号", new Appeal { UserName = "账号" }.ShowName);
Assert.AreEqual(0, emptyList.Count);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 核对缺列、HTML 实体、时间与标志位、角色与权限、重复角色、空名单、已封禁和申诉的兼容表示。分别检查 has_more 数字、布尔和缺失形式。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 覆盖吧务日志权限和申诉模型'`

### Task 6: 主题与恢复

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/Mapping/Models/Threads/CommentMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/CommentsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/ForumTMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/PageTMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/PostMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/PostsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverContentMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverInfoMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverPageMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverUserMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoversMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/ShareThreadMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/TabMapMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/ThreadMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/ThreadsMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Threads/UserInfoTMapper.cs`、`AioTieba4DotNet/Models/Threads/Comment.cs`、`AioTieba4DotNet/Models/Threads/Comments.cs`、`AioTieba4DotNet/Models/Threads/ForumT.cs`、`AioTieba4DotNet/Models/Threads/PageT.cs`、`AioTieba4DotNet/Models/Threads/Post.cs`、`AioTieba4DotNet/Models/Threads/Posts.cs`、`AioTieba4DotNet/Models/Threads/Recover.cs`、`AioTieba4DotNet/Models/Threads/RecoverInfo.cs`、`AioTieba4DotNet/Models/Threads/RecoverPage.cs`、`AioTieba4DotNet/Models/Threads/RecoverUser.cs`、`AioTieba4DotNet/Models/Threads/Recovers.cs`、`AioTieba4DotNet/Models/Threads/ShareThread.cs`、`AioTieba4DotNet/Models/Threads/TabMap.cs`、`AioTieba4DotNet/Models/Threads/Thread.cs`、`AioTieba4DotNet/Models/Threads/Threads.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Mapping/ThreadModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/RecoveryModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/CommentModelTests.cs`。

**Interfaces:**
- Consumes: `TabMap TabMapMapper.FromTbData(SearchPostForumResIdl.Types.DataRes? data)`、`RecoverInfo RecoverInfoMapper.FromTbData(JObject? data)`。
- Produces: 主题、帖子、评论、恢复与分区模型的可观察断言。

- [ ] **1. AbsentParentDiffersFromEmptyTabsAndDuplicateNames 检查缺父消息、空列表和重复名**

```csharp
Assert.AreEqual(0, TabMapMapper.FromTbData(null).Count);
Assert.AreEqual(17, tabs["精华"]);
Assert.IsFalse(tabs.ContainsKey("其他"));
Assert.AreEqual(string.Empty, RecoverInfoMapper.FromTbData(null).Text);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 覆盖楼层、评论有无、分享、分页、头像、分区字典的大小写与枚举、恢复贴正文与标题、作者、空输入。区分可缺失的父对象和生成只读集合。核查空值、边界与异常等价。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 补齐主题评论分区和回收站映射'`

### Task 7: 用户资料与等级

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/Mapping/Models/Users/UserForumInfoMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoGuInfoAppMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoGuInfoWebMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoJsonMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoPanelMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoPfMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoSelfInitMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoTUidMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoUfMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/VirtualImagePfMapper.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Mapping/UserProfileModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/UserForumModelTests.cs`。

**Interfaces:**
- Consumes: `UserForumInfo UserForumInfoMapper.FromTbData(JObject data)` 与资料入口的各个用户映射器。
- Produces: 资料来源独立的空值、等级、头像和回退断言。

- [ ] **1. MissingForumParentAndExplicitFieldsMapIndependently 按缺父对象、空对象、完整对象和允许空值分组**

```csharp
Assert.IsFalse(empty.IsFollow);
Assert.IsTrue(full.IsFollow);
Assert.AreEqual(17, full.FollowDays);
Assert.AreEqual(3, full.SignDays);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 对比各来源资料和头像字段，逐个核查未命中的空值路径。保留 JSON 缺字段与显式空字段差别。只对已证明非空的生成属性作等价精简。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 区分用户资料来源与贴吧等级字段边界'`

### Task 8: 通知、用户列表与内容

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/Mapping/Models/Users/AtMessageMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/AtMessagesMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/BlacklistOldUsersMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/BlacklistUserMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/BlacklistUsersMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/HomepageMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/RankUsersMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/ReplyMessageMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/ReplyMessagesMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserThreadMapper.cs`、`AioTieba4DotNet/Internal/Mapping/Models/Users/UserThreadsMapper.cs`、`AioTieba4DotNet/Models/Users/AtMessage.cs`、`AioTieba4DotNet/Models/Users/AtMessages.cs`、`AioTieba4DotNet/Models/Users/Homepage.cs`、`AioTieba4DotNet/Models/Users/LoginResult.cs`、`AioTieba4DotNet/Models/Users/RankUser.cs`、`AioTieba4DotNet/Models/Users/RankUsers.cs`、`AioTieba4DotNet/Models/Users/ReplyMessage.cs`、`AioTieba4DotNet/Models/Users/ReplyMessages.cs`、`AioTieba4DotNet/Models/Users/UserPost.cs`、`AioTieba4DotNet/Models/Users/UserPostGroups.cs`、`AioTieba4DotNet/Models/Users/UserPosts.cs`、`AioTieba4DotNet/Models/Users/UserThread.cs`、`AioTieba4DotNet/Models/Users/UserThreads.cs`、`AioTieba4DotNet/Models/Users/VirtualImagePf.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Mapping/UserActivityModelTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Mapping/UserListModelTests.cs`。

**Interfaces:**
- Consumes: `RankUsers RankUsersMapper.FromHtml(string body)`、`ReplyMessages ReplyMessagesMapper.FromTbData(ReplyMeResIdl.Types.DataRes data)`。
- Produces: 排名、提及、回复、名单、个人内容和资料公开模型的余项全部核清。

- [ ] **1. IncompleteRankRowsAreSkippedAndNamesDecoded 对比空表与多行数据**

```csharp
Assert.AreEqual(0, RankUsersMapper.FromHtml("").Count);
Assert.AreEqual(2, validUsers.Count);
Assert.AreEqual(1, filteredUsers.Count);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Mapping"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 用合法与不完整 HTML 比较行筛选和实体还原。验证通知内容、空分页、用户内容集合及派生属性和错误映射。汇总所有手写文件的剩余缺口，逐一回到归属任务。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 复核用户活动列表和排名输出'`

### Task 9: 两轮独立验收和证据

**Files:**
- 只读核对 `Directory.Build.targets`、`AioTieba4DotNet.Tests.Governance/Support/CoverageReport.cs`、`AioTieba4DotNet.Tests.Governance/README.md`。
- 新增或修改 `docs/superpowers/plans/2026-12-28-v3-mapping-coverage.md`。

**Interfaces:**
- Consumes: [仓库门槛](../../../Directory.Build.targets) 和 `CoverageReport.Read(Stream cobertura, Stream json)`，主会话提供最终源码提交及独立构建目录。
- Produces: 本计划新增「最终验收」一节，记录每轮提交、平台、分母、结果和差异。只提交验收文档。

- [ ] **1. 核对原始命中数并用单个分支丢失的副本验证拒绝不一致**

```csharp
Assert.IsTrue(counts.Lines > 0 && counts.Branches > 0);
Assert.AreEqual(counts.Lines, counts.HitLines);
Assert.AreEqual(counts.Branches, counts.HitBranches);
```

- [ ] **2. 核实起点。** 对每轮采集运行下列指定报告的命令。真实 XML 与 JSON 应通过，改坏副本必须失败。

- [ ] **3. 完成本项行为验证。** 仅在被测副本或验证工具执行上述等值判断，不改生产和仓库门槛。复验下文清单。任何遗漏都要回归所属实现与审查，重新锁定代码提交再采集。

- [ ] **4. 复验。** 同一筛选全通过，两轮行与分支各自的原始缺口均为零，两个门槛均退出 0，复核报告与源码一致。

- [ ] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='docs: 记录 WebSocket 修复与双百分百覆盖率验收'`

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
