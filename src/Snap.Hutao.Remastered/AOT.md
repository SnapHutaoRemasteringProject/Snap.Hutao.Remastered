# AOT 开发与验收项目：用途与操作

以下两个项目都用于生成和验证生产数据库代码，位于本目录并加入 slnx 的 AOT Development 分组。主应用不会启动或打包它们，也不安装后台服务；正常启动项目仍选 Snap.Hutao.Remastered。
保留源码；bin/obj 是本机产物，不提交。当前所有命令均使用 Debug。

| 工具 | 解决什么问题 | 输入 → 输出 | 什么时候用 |
|---|---|---|---|
| Snap.Hutao.Database.Schema | Native AOT 不能依赖 EF 在启动时反射发现、执行迁移 | 应用 Migrations 中的原迁移/快照 → Core/Database/Schema 下的 SQL 与迁移目录 | 增删改迁移、升级 EF 后重新生成；提交前检查和历史库对照 |
| Snap.Hutao.Database.Model | EF 原生程序不能在运行时构造模型、编译 LINQ 查询 | 真实生产上下文/25 个实体/查询/JSON DTO → Compiled 下的模型、访问器、官方查询拦截器 | 实体映射、查询、持久化 JSON 或 EF 版本变化后生成并实际原生运行 |



两个独立 AotSmoke 测试项目已按用户要求移除；它们不参与应用功能，也不负责生成生产代码。原生生产数据层验证保留在 Model 的 -Native 入口，历史升级对照保留在 Schema 的 --verify 入口。

## 开发者怎么运行

仓库根目录：

```powershell
# 本地解决方案构建：自动按顺序更新生成产物
dotnet build src/Snap.Hutao.Remastered/Snap.Hutao.Remastered.slnx -c Debug -p:Platform=x64

# 显式生成并运行托管验收
./scripts/Generate-DatabaseAot.ps1

# 检查生成内容并执行原生数据宿主验收
./scripts/Generate-DatabaseAot.ps1 -Check -Native
```

主应用通过仅用于构建顺序的 ProjectReference 引用 Model，Model 再引用 Schema。Schema 构建后生成 SQL 与迁移目录；Model 在编译前先引导生成模型/访问器，再生成查询拦截器，最后编译完整宿主。主应用在项目引用构建完成后重新收集生成文件。直接构建主 csproj、Visual Studio 解决方案构建和 Cake 发布均使用该依赖链。普通编译不执行历史库和原生验收；显式脚本保留完整验证。Model 使用 MSBuild 增量输入与输出，生成器只在文件内容变化时写入。生成代码仍提交到仓库，CI 仅更新工作区；提交模型、查询、迁移或依赖变更时一并提交生成差异。

Schema 的同名空上下文仅用于读取历史迁移，**不能拿它执行 migrations add 创建新生产迁移**。
新增迁移需要包含生产模型和完整历史快照的设计时环境；当前 Model 工具尚未提供这条创作流程。已使用过的迁移 ID 必须保留，不能因修改旧迁移或整理 Git 历史而删除。

## 数据库到底如何变化

应用启动仅执行已生成且校验通过的待执行 SQL；不启动上述工具。已有迁移记录不重写，不删除用户库，不支持自动降级。
2026-11-12 恢复的是旧提交 7a7a03a7e 中已经使用过的 20261022144006_MakeBackpackEquippedAvatarIdNullable：

- 该 ID 已在旧数据库的 __EFMigrationsHistory 中出现，后来源码被清理；只保留 47 条的 AOT 登记表会错误拒绝这种 48 条历史。
- SQL 将 backpack_items.EquippedAvatarId 的旧 NOT NULL/default-0 约束修正为可空，复制原物品数据并恢复原索引/外键。
- 已经记录第 48 条的数据库启动时不重跑、不修改记录；只有前 47 条的库才执行这条修复。

ProductVersion 是 EF 生成器的完整版本，MigrationId 才标识应用过哪条迁移。当前版本只在 DatabaseMigrations.EfProductVersion 中生成一次，执行每条 SQL 后在同一事务里参数化登记；SQL 文件只保留结构/数据操作，避免包补丁版本造成每份 SQL 都变化。旧库里 10.0.x、11.0.0-rc.x 的记录原样保留。
全部 csproj 包版本统一在根 Directory.Packages.props 管理。.NET 配套 NuGet 包和 EF Core 包共同使用 HutaoDotNetPackageVersion=11.*，通过正常 NuGet 还原获取稳定 11 系列版本。生成项目与应用使用相同的中心包版本配置，无额外版本变量、生成版本相等校验或构建时还原覆盖。SQL 内容哈希仍保留，显式 --check 验证生成内容。

.NET SDK 是构建工具链，net11.0 是目标框架，.NET Runtime 是执行托管工具的运行时；EF Core Runtime/SQLite Provider/Design 是独立的 NuGet 包。dotnet-ef 是可选的命令行工具，官方要求其工具包与 EF 运行时主版本匹配；本仓库直接调用 Design 服务，因此无需安装或固定 dotnet-ef。SDK 不通过 global.json 固定补丁或功能版本带。需要主动获取最新浮动包时可运行 `dotnet restore src/Snap.Hutao.Remastered/Snap.Hutao.Remastered.slnx --force-evaluate`，随后正常构建。11.* 是 NuGet 还原规则，不意味着应用启动时自动更新。

官方参考：[EF Core 安装与工具版本](https://learn.microsoft.com/en-us/ef/core/get-started/overview/install)、[Native AOT 与预编译查询](https://learn.microsoft.com/en-us/ef/core/performance/nativeaot-and-precompiled-queries)、[MSBuild 集成](https://learn.microsoft.com/en-us/ef/core/cli/msbuild)、[SDK 选择](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json)。

## 为什么显式保存 SQL，官方 AOT 路线是什么

当前仍然是在应用启动时升级数据库，只是执行预先生成的 SQL，而不是调用 EF Database.Migrate()。
[EF 11 的 Migrate 源码](https://github.com/dotnet/efcore/blob/v11.0.0/src/EFCore.Relational/Extensions/RelationalDatabaseFacadeExtensions.cs)仍明确标为 RequiresDynamicCode，并建议 migration bundle 或其他执行方式。
[官方部署文档](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying)提供 bundle、SQL、CLI 和运行时迁移等方案，没有要求所有 AOT 应用采用同一种部署方式。

本项目选择保留原 C# 迁移为事实来源，由 EF 官方 SQL 生成器提前生成并嵌入 SQL，以便纯原生主进程启动时自动升级个人 SQLite 库，不引入额外 CoreCLR 迁移进程。SQL 是生成结果，不是另一套手工维护的数据库定义；结构变化的差异应能审查，版本号变化已集中处理。
查询方面仍使用官方 compiled model/UnsafeAccessors/预编译查询拦截器；它们解决模型和查询运行，不会令 Database.Migrate 自动获得 AOT 支持。

当前验证覆盖登记的 48 条迁移，以及已发布过的旧 NOT NULL 列变体。它不等于覆盖 Git 历史中所有被删除、改写的迁移分支；其他未知 ID 仍拒绝修改，并给出具体不匹配记录。
实现与详细验证见 [数据库说明](https://snaphutaorp.org/zh/development/maintainers/database-aot)，应用交付见 [AOT 报告](https://snaphutaorp.org/zh/development/maintainers/aot-readiness)。

Fixtures、样本生成器及文件格式基准检查已按用户要求移除。Model 保留真实实体 CRUD 和基本 JSON 往返；不再声称覆盖原先五份深层旧格式样本。
