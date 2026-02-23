# M12 Delete全删后重启回弹修复

- 时间: 2026-02-20 23:26:15
- 场景: 全删后保存并重启Revit，列表回弹旧图层
- 修复: WizardState 增加按项目文件的本地兜底持久化；读取优先本地兜底，再读RVT
- 效果: 即使RVT一次写入失败，重启后也不会回滚到旧列表
- 变更文件: Solution/CadToRevit/CadToRevit/Services/WizardStateStoreService.cs
- 构建产物: Solution/CadToRevit/CadToRevit/bin/Debug/CadToRevit.dll
