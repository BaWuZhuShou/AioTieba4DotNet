# AioTieba4DotNet.Tests.Online

在线测试只运行于 `net11.0`，避免针对库的两个目标框架重复写入。MSTest 4.5.3 在同一次运行中串行执行用例，每个用例独立准备数据、验证结果并清理。用例之间不依赖执行顺序。一个用例失败后，其他满足前提的用例仍会执行。

## 预览与常规验证

在仓库根目录运行以下命令，只列出常规场景。任何测试命令都可以加上 `--list-tests` 预览匹配结果。

```bash
dotnet test AioTieba4DotNet.Tests.Online --configuration Release --filter "TestCategory=Tier:Safe" --list-tests
```

命令行未指定筛选条件时，Online 项目默认选择 `Tier:Safe`。**常规场景包含真实写入**，请使用专用测试资源。运行命令如下。

```bash
dotnet test AioTieba4DotNet.Tests.Online --configuration Release --filter "TestCategory=Tier:Safe"
```

## 受限验证

受限的吧务和管理场景需显式选择 `Tier:Restricted`。先开启 `restricted.optIn`，再配置专用账号、对应权限和测试资源。缺少必要条件时，用例会在写入前停止。

```bash
dotnet test AioTieba4DotNet.Tests.Online --configuration Release --filter "TestCategory=Tier:Restricted"
```

## 按接口筛选

从[公开 API 覆盖矩阵](../docs/related/public-api-coverage-matrix.md)选择有直接在线验证的接口，用 `&` 组合对应的 `Tier:*` 和 `Api:*` 条件。例如，要验证贴吧信息查询，可以运行下面的命令。

```bash
dotnet test AioTieba4DotNet.Tests.Online --configuration Release --filter "TestCategory=Tier:Safe&TestCategory=Api:Forums.GetForumAsync"
```

环境模板和清理机制见 [Platform](../AioTieba4DotNet.Tests.Platform/README.md)。无须访问线上服务时，请使用 [Governance 离线验证命令](../AioTieba4DotNet.Tests.Governance/README.md)。
