# M12 Delete 不生效二次修复

- 时间: 2026-02-20 23:13:26
- 现象: Delete后直接关闭/Cancel，重开仍出现旧图层
- 修复: 当MapRows为空时，强制清空 SessionCache + RVT WizardState + LayerOverride 持久化
- 兼容: RVT读取放宽为可读取最新文档状态，减少上下文签名不一致导致的回滚
- 变更文件:
  - Solution/CadToRevit/CadToRevit/Commands/WallWizardCommand.cs
  - Solution/CadToRevit/CadToRevit/Services/WizardSessionCache.cs
  - Solution/CadToRevit/CadToRevit/Services/WizardStateStoreService.cs
- 构建产物: Solution/CadToRevit/CadToRevit/bin/Debug/CadToRevit.dll
