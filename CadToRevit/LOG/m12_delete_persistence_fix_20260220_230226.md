# M12 Delete 持久化修复

- 时间: 2026-02-20 23:02:26
- 问题: Delete后直接关闭窗口未触发持久化，重开仍恢复旧列表
- 修复: 主窗口关闭分支也会同步保存当前MapRows到 Session + RVT
- 变更文件: Solution/CadToRevit/CadToRevit/Commands/WallWizardCommand.cs
- 编译: Debug 通过，输出 bin/Debug/CadToRevit.dll
