# 文档站 Dependabot 告警修复 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 逐条修复原有 12 条告警及同一锁文件新增的 5 条告警，保持手写库和生成器行、分支覆盖率各 100%。

**Architecture:** 文档站唯一直接开发依赖为 VitePress 1.6.4。仅对其无法自行升级到安全版本的 Vite 使用限定父包的 pnpm 覆盖，其余依赖沿用原有版本范围。按依赖链串行实施，每条告警分别验收。

**Tech Stack:** pnpm 10.14.0、VitePress 1.6.4、.NET SDK 11.0.101、Governance、Coverlet。

**Spec:** 本页的[告警清单](#告警清单)及[覆盖率复核步骤](../../../AioTieba4DotNet.Tests.Governance/README.md#采集和复核覆盖率)。基线为 `81f59cc`。

## Global Constraints

- 仅修改文档站依赖清单、锁文件和本计划。保留 VitePress 稳定版、现有站点配置、.NET 契约、测试和覆盖率规则。禁止忽略告警、放宽依赖检查、开启 Online 或推送。
- 每项由不同的实施和审查子代理完成。主会话核验后按路径本地提交，子代理不提交。
- 每项先用 `pnpm --dir docs audit --json` 复现对应公告，再对照表格检查锁文件内该包的所有版本和安装后的依赖链。修复后本项公告均须消失，并保留前项成果。
- 每项执行 `pnpm --dir docs install --frozen-lockfile --strict-peer-dependencies` 和 `pnpm --dir docs run build`。检查退出码、页面和链接，不在公开产物中包含维护指南、内部设计或计划。

## Review Focus

1. VitePress 的 Vite 范围为 `^5.4.14`，检查插件与开发服务器能否共同使用修复版，见任务 1。
2. 旧 esbuild 和平台包不能随另一条依赖链残留，见任务 1。
3. Vue 的编译器、运行时与服务端渲染器应保持版本一致，见任务 2。
4. PostCSS 的多条引入路径均应使用修复版，同时检查 nanoid 与 source-map-js，见任务 3。
5. 单看四舍五入后的百分比可能掩盖遗漏，终验比对同轮报告的命中数和分母。

## 告警清单

2026-12-28 从 GitHub 读取的开放告警全部指向 `docs/pnpm-lock.yaml`。其中 #17 至 #21 于当日 10:00 UTC 新增。下表列出各告警在本次升级分支上的首个修复版本。链接分别指向仓库记录和公开公告。

| 编号 | 级别 | 依赖 | 首个修复版 | 任务 |
| --- | --- | --- | --- | --- |
| [#16](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/16) | 严重 | `vite` | [6.4.6](https://github.com/advisories/GHSA-p4f5-76q4-ffq7) | 1 |
| [#18](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/18) | 高危 | `vite` | [6.4.4](https://github.com/advisories/GHSA-587h-7wmj-h5pm) | 1 |
| [#17](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/17) | 高危 | `@vue/server-renderer` | [3.5.42](https://github.com/advisories/GHSA-g2v6-rqmx-r4w6) | 2 |
| [#14](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/14) | 高危 | `source-map-js` | [1.2.2](https://github.com/advisories/GHSA-68fv-2mgg-jv7q) | 3 |
| [#13](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/13) | 高危 | `nanoid` | [3.3.12](https://github.com/advisories/GHSA-xwg4-73v4-xw9w) | 3 |
| [#8](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/8) | 高危 | `postcss` | [8.5.18](https://github.com/advisories/GHSA-r28c-9q8g-f849) | 3 |
| [#7](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/7) | 高危 | `postcss` | [8.5.12](https://github.com/advisories/GHSA-6g55-p6wh-862q) | 3 |
| [#20](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/20) | 中危 | `vite` | [6.4.4](https://github.com/advisories/GHSA-rq7h-c2jc-7f22) | 1 |
| [#19](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/19) | 中危 | `vite` | [6.4.4](https://github.com/advisories/GHSA-r825-w8mm-5pxw) | 1 |
| [#15](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/15) | 中危 | `vite` | [6.4.4](https://github.com/advisories/GHSA-698v-4r3x-3vcv) | 1 |
| [#11](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/11) | 中危 | `postcss` | [8.5.23](https://github.com/advisories/GHSA-fxqj-rqcc-2cmp) | 3 |
| [#6](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/6) | 中危 | `vite` | [6.4.3](https://github.com/advisories/GHSA-v6wh-96g9-6wx3) | 1 |
| [#5](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/5) | 中危 | `vite` | [6.4.3](https://github.com/advisories/GHSA-fx2h-pf6j-xcff) | 1 |
| [#3](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/3) | 中危 | `postcss` | [8.5.10](https://github.com/advisories/GHSA-qx2v-qp2m-jg93) | 3 |
| [#2](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/2) | 中危 | `vite` | [6.4.2](https://github.com/advisories/GHSA-4w7w-66w2-5vf9) | 1 |
| [#1](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/1) | 中危 | `esbuild` | [0.25.0](https://github.com/advisories/GHSA-67mh-4wv8-2f99) | 1 |
| [#21](https://github.com/BaWuZhuShou/AioTieba4DotNet/security/dependabot/21) | 低危 | `vite` | [6.4.4](https://github.com/advisories/GHSA-9jrq-w75r-8gcw) | 1 |

---

### Task 1: 优先升级 Vite 及 esbuild

**Files:** 修改 `docs/package.json`、`docs/pnpm-lock.yaml`。

**Interfaces:** VitePress 1.6.4 与 `@vitejs/plugin-vue` 解析到同一个 Vite 6，后续任务沿用此锁文件。

- [x] 确认 Vite 5.4.21 和 esbuild 0.21.5 命中 #16、#18、#20、#19、#15、#6、#5、#2、#1、#21。
- [x] 在 `pnpm.overrides` 中仅将 `vitepress@1.6.4>vite` 指向 `^6.4.6`，用 pnpm 更新锁文件。检查 esbuild 为 `0.25.x` 且各平台包随之升级。
- [x] 运行公共检查，确认上述 10 条逐一通过。只在本机回环短暂启动修复后的开发服务器，检查首页、快速开始页和客户端模块可加载，随后关闭。
- [x] 主会话提交 `fix(docs): 升级 Vite 及 esbuild 修复文档开发服务器告警`，独立审查本项差异。

### Task 2: 同步 Vue 服务端渲染器与运行时

**Files:** 修改 `docs/pnpm-lock.yaml`。

**Interfaces:** 在任务 1 的 Vite 解析结果上，让 Vue 及其配套编译器、运行时和渲染器共享同一 3.5 补丁版本。

- [x] 确认 `@vue/server-renderer` 3.5.31 命中 #17。
- [x] 用 pnpm 定向更新 Vue 与 `@vue/shared` 至 3.5.48，核对服务端渲染器及 Vue 的对应依赖，不额外添加直接依赖或覆盖。
- [x] 运行公共检查，确认 #17 通过，核对构建出的首页、快速开始和模块参考页含正文及导航。
- [x] 主会话提交 `fix(docs): 同步 Vue 和服务端渲染器的安全补丁`，独立审查本项差异。

### Task 3: 更新 PostCSS 及其两个传递依赖

**Files:** 修改 `docs/pnpm-lock.yaml`。

**Interfaces:** 保留前两项结果，Vite、Vue 编译器和 VitePress 使用同一份 PostCSS。

- [x] 确认 source-map-js 1.2.1、nanoid 3.3.11 和 PostCSS 8.5.8 命中 #14、#13、#8、#7、#11、#3。
- [x] 用 pnpm 定向更新 PostCSS 至 8.5.35，检查其依赖 nanoid 3.3.20 和 source-map-js 1.3.0。同步核对 npm 审计另报的 `GHSA-28wg-ghj8-5hjv`、`GHSA-2v37-7h3g-55p8`。
- [x] 运行公共检查，确认本项 6 条和此前 11 条逐一通过，完整审计返回 0，站点样式资源可解析。
- [x] 主会话提交 `fix(docs): 更新 PostCSS、nanoid 和 source-map-js`，独立审查本项差异。

## 终验

- [x] 从干净的文档目录按锁安装、构建、审计。比对页面集合、站内链接和资源，核对内部资料未公开。复核全部 17 条记录及两条额外审计项。
- [x] 清除测试进程的 `TIEBA_ONLINE_ENABLED` 和 `TIEBA_COVERAGE_REPORT`，按根 README 锁定还原并构建 Release，按 Governance README 串行执行完整离线测试、Coverlet 门槛和报告复核。对比基线 8,341 行及 2,495 个分支，全数命中。
- [x] 分别记录本地结果和 GitHub 开放状态，供整分支独立审查。

## 本地验收记录

2026-12-28，以 `81f59cc` 为升级前基线。三组修复均先复现相关公告，再核对锁文件、安装树和完整审计，并由独立审查者复核。下表按本地提交统计。验收时远端 `master` 仍为 `81f59cc`，GitHub 仍列出 17 条开放告警。

| 提交 | 实际解析结果 | 累计通过的开放告警 | pnpm 剩余公告 |
| --- | --- | --- | --- |
| `81f59cc` | 原始锁文件 | 0/17 | 19 |
| `13971e9` | Vite 6.4.6、esbuild 0.25.12 | 10/17 | 9 |
| `4c68105` | Vue、服务端渲染器、编译器和运行时 3.5.48 | 11/17 | 8 |
| `2510a8f` | 所有路径统一使用 PostCSS 8.5.35、nanoid 3.3.20、source-map-js 1.3.0 | 17/17 | 0 |

- 额外两条 nanoid 公告在 GitHub 的记录为自动关闭的 #9 和 #12。最终审计退出 0，未忽略任何公告。Vite 6 的覆盖仅匹配 VitePress 1.6.4，变更 VitePress 版本时需重新核对 Vite 解析结果。
- 干净目录严格冻结安装、构建和再次解析通过。19 页的标题、可见正文、链接和锚点与基线一致，820 个站内链接和 310 个锚点引用均有效。桌面及手机尺寸下，首页、快速开始、API 参考和本地搜索均可用。
- `2510a8f` 锁定还原和双目标 Release 构建通过，Governance 1,189 项全部通过，报告复核 40 项全部通过。对照同轮 XML、JSON 和 PDB，库命中 8,207/8,207 行、2,461/2,461 分支，生成器命中 134/134 行、34/34 分支。覆盖位置与基线相同。未执行 Online。
- pnpm 沿用跳过 esbuild 安装脚本的默认策略，本机编译转换和文档构建通过。开发时打开搜索会触发 Vite 6 的 `/@localSearchIndex` 热更新提示。实测升级前后修改 Markdown 均能刷新正文，新增标题均需重启开发服务器后才能搜到。
- 重新解析时，pnpm 为原有的 `@ungap/structured-clone@1.3.0` 补记了弃用提示。该包未出现在此次 Dependabot 开放清单及 pnpm 审计结果中，本轮未改变其版本。
