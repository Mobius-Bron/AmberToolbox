# 发布流程

常规推送只做构建与测试。公开发布由维护者有意修改 `.github/release-version.txt` 触发，或在 GitHub Actions 的 **Publish Windows release** 中手动运行。仅上游仓库的 main 分支满足工作流条件。提交前请先复核版本号和变更内容。

1. 同步 `Directory.Build.props`、`install.cmd`、更新记录与发布说明 `docs/releases/vX.Y.Z.md`。发布标记使用 `vX.Y.Z`。
2. 运行 `build.cmd` 和 `examples/smoke.ps1`，核对中英文 README 中的两个下载链接。在 PowerShell 7 执行 `./scripts/package.ps1` 创建全新发布包。已有包不会被覆盖，重复验证时使用 `-Destination` 指向新的目录。
3. 发布单文件图形应用和完整 ZIP。顶层入口依赖相邻的 dist 目录。ZIP 包含启动脚本、许可证、指定的文档与示例。不要把个人历史、扫描结果、用户名、实机截图或构建缓存放进发行资产。
4. 将发布标记与对应版本一起合入 main。工作流在 Windows 上重新构建、测试和解压核验，随后独立的发布任务检查 SHA-256，再以触发提交为目标创建标签和 Release。只有发布任务可写仓库。
5. 打开 Releases，验证标签指向的提交、独立 EXE、便携 ZIP 和各自的 SHA-256 文件。若版本已存在，工作流不会替换资产。若上传中断，请先核对草稿再决定如何处理。

本地和 Actions 的 SDK 补丁、构建路径及 ZIP 时间戳可能不同，校验下载时务必使用对应发布页的摘要。
