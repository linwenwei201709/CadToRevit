# M12 删除后重启仍回弹修复(上下文) 

- 时间: 2026-02-20 23:29:47
- 根因: 删空后写入WizardState使用空context，重启加载时context不匹配导致忽略空状态并回读旧数据
- 修复: 删空时按当前context写入空MapRows，不再使用空context清理
- 变更文件:
  - Solution/CadToRevit/CadToRevit/Commands/WallWizardCommand.cs
  - Solution/CadToRevit/CadToRevit/Services/WizardStateStoreService.cs
- 构建产物: Solution/CadToRevit/CadToRevit/bin/Debug/CadToRevit.dll
