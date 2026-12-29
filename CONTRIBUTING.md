# 参与开发

使用 Windows x64 与 .NET 10 SDK。先运行 `build.cmd`。采集器放在 Core 层，桌面和 CLI 共用结果。为未提供、访问受限、空设备集、数值范围和异常路径补充测试。修改字段含义前请检查契约版本兼容性。

单元测试使用合成数据。实机验证可在本机运行 examples/smoke.ps1。不要把个人电脑的日志、报告、设备标识或本地模型写入仓库。提交前运行 `dotnet format whitespace AmberToolbox.slnx` 并核实第三方声明。
