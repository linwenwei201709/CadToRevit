using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Autodesk.Revit.DB;
using CadToRevit.Models.Mapping;
using CadToRevit.Services.Diagnostics;

namespace CadToRevit.Services
{
    /// <summary>
    /// 图层覆盖存储数据模型：包含按图层覆盖与按类别默认两部分。
    /// </summary>
    public sealed class LayerOverrideStoreData
    {
        public Dictionary<string, AdvancedSettingsRow> LayerOverrides { get; set; } =
            new Dictionary<string, AdvancedSettingsRow>(StringComparer.OrdinalIgnoreCase);

        public Dictionary<MapCategory, AdvancedSettingsRow> CategoryDefaults { get; set; } =
            new Dictionary<MapCategory, AdvancedSettingsRow>();

        public string LoadSource { get; set; }
    }

    /// <summary>
    /// 图层覆盖持久化服务：负责 RVT、AppData、导入导出的读写与迁移。
    /// </summary>
    public static class LayerOverrideStoreService
    {
        /// <summary>
        /// 加载覆盖配置（优先 RVT，其次 AppData，再尝试旧版迁移）。
        /// </summary>
        public static LayerOverrideStoreData Load(Document doc = null)
        {
            LayerOverrideStoreData data = TryLoadFromRvt(doc);
            if (HasAnyData(data))
            {
                data.LoadSource = "RVT";
                return data;
            }

            data = TryLoadFromPath(GetStorePath());
            if (HasAnyData(data))
            {
                data.LoadSource = "AppData";
                return data;
            }

            LayerOverrideStoreData migrated = TryMigrateLegacyOverrides();
            if (HasAnyData(migrated))
            {
                SaveData(doc, migrated);
                migrated.LoadSource = "LegacyMigrated";
                return migrated;
            }

            return CreateEmpty("None");
        }

        /// <summary>
        /// 将当前映射行保存为覆盖配置。
        /// </summary>
        public static void Save(Document doc, IEnumerable<MapRow> rows)
        {
            LayerOverrideStoreData data = BuildFromRows(rows);
            SaveData(doc, data);
        }

        /// <summary>
        /// 导出覆盖配置为 JSON 文件。
        /// </summary>
        public static bool ExportProfile(string filePath, IEnumerable<MapRow> rows)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            try
            {
                LayerOverrideStoreData data = BuildFromRows(rows);
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                WriteToPath(filePath, data);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 从 JSON 文件导入完整覆盖配置（图层覆盖 + 类别默认）。
        /// </summary>
        public static LayerOverrideStoreData ImportProfileFull(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return CreateEmpty("ImportMissing");
            }

            LayerOverrideStoreData data = TryLoadFromPath(filePath);
            data.LoadSource = "Import";
            return data;
        }

        /// <summary>
        /// 从 JSON 文件导入图层覆盖字典。
        /// </summary>
        public static Dictionary<string, AdvancedSettingsRow> ImportProfile(string filePath)
        {
            return ImportProfileFull(filePath).LayerOverrides;
        }

        /// <summary>
        /// 从映射行构建可持久化覆盖数据。
        /// </summary>
        private static LayerOverrideStoreData BuildFromRows(IEnumerable<MapRow> rows)
        {
            LayerOverrideStoreData data = CreateEmpty("Build");
            foreach (MapRow row in rows ?? Enumerable.Empty<MapRow>())
            {
                if (row == null)
                {
                    continue;
                }

                AdvancedSettingsRow settings = row.Settings;
                if (settings == null)
                {
                    continue;
                }

                if (settings.EnableLayerOverride && !string.IsNullOrWhiteSpace(row.RawLayerName))
                {
                    data.LayerOverrides[row.RawLayerName] = CloneSettings(settings);
                }

                if (settings.ApplyAsCategoryDefault)
                {
                    data.CategoryDefaults[row.Category] = CloneSettings(settings);
                }
            }

            return data;
        }

        /// <summary>
        /// 保存数据到 RVT 与 AppData。
        /// </summary>
        private static void SaveData(Document doc, LayerOverrideStoreData data)
        {
            string payload = Serialize(data);
            TryWriteToRvt(doc, payload);
            WriteToPath(GetStorePath(), data);
        }

        /// <summary>
        /// 尝试从 RVT 项目存储读取覆盖配置。
        /// </summary>
        private static LayerOverrideStoreData TryLoadFromRvt(Document doc)
        {
            if (doc == null)
            {
                return null;
            }

            try
            {
                string payload = ProjectSettingsStorageService.Read(doc);
                if (string.IsNullOrWhiteSpace(payload))
                {
                    return null;
                }

                return Deserialize(payload);
            }
            catch (Exception ex)
            {
                DiagnosticRecorder.AppendDebug("[Store] RVT load failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// 尝试从指定路径读取覆盖配置。
        /// </summary>
        private static LayerOverrideStoreData TryLoadFromPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return CreateEmpty("PathMissing");
            }

            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(LayerOverrideStoreDto));
                    LayerOverrideStoreDto dto = serializer.ReadObject(fs) as LayerOverrideStoreDto;
                    return FromDto(dto);
                }
            }
            catch
            {
                return CreateEmpty("PathInvalid");
            }
        }

        /// <summary>
        /// 将覆盖配置写入指定路径文件。
        /// </summary>
        private static void WriteToPath(string path, LayerOverrideStoreData data)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using (FileStream fs = File.Create(path))
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(LayerOverrideStoreDto));
                serializer.WriteObject(fs, ToDto(data));
            }
        }

        /// <summary>
        /// 将序列化内容写入 RVT（必要时开启事务）。
        /// </summary>
        private static void TryWriteToRvt(Document doc, string payload)
        {
            if (doc == null)
            {
                return;
            }

            Action writeAction = () => ProjectSettingsStorageService.Write(doc, payload);
            try
            {
                if (doc.IsModifiable)
                {
                    writeAction();
                    return;
                }

                using (Transaction tx = new Transaction(doc, "CadToRevit Save Layer Overrides"))
                {
                    tx.Start();
                    writeAction();
                    tx.Commit();
                }
            }
            catch (Exception ex)
            {
                DiagnosticRecorder.AppendDebug("[Store] RVT write failed: " + ex.Message);
            }
        }

        /// <summary>
        /// 将覆盖数据序列化为 JSON 字符串。
        /// </summary>
        private static string Serialize(LayerOverrideStoreData data)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(LayerOverrideStoreDto));
                serializer.WriteObject(ms, ToDto(data));
                ms.Position = 0;
                using (StreamReader reader = new StreamReader(ms))
                {
                    return reader.ReadToEnd();
                }
            }
        }

        /// <summary>
        /// 将 JSON 字符串反序列化为覆盖数据。
        /// </summary>
        private static LayerOverrideStoreData Deserialize(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return CreateEmpty("DeserializeEmpty");
            }

            using (MemoryStream ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)))
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(LayerOverrideStoreDto));
                LayerOverrideStoreDto dto = serializer.ReadObject(ms) as LayerOverrideStoreDto;
                return FromDto(dto);
            }
        }

        /// <summary>
        /// 运行时数据转换为 DTO。
        /// </summary>
        private static LayerOverrideStoreDto ToDto(LayerOverrideStoreData data)
        {
            LayerOverrideStoreDto dto = new LayerOverrideStoreDto
            {
                Version = 2,
                UpdatedAt = DateTime.Now.ToString("o")
            };

            foreach (KeyValuePair<string, AdvancedSettingsRow> kv in data?.LayerOverrides ?? new Dictionary<string, AdvancedSettingsRow>())
            {
                if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value == null)
                {
                    continue;
                }

                LayerOverrideEntryDto entry = ToEntry(kv.Key, kv.Value);
                dto.Overrides.Add(entry);
            }

            foreach (KeyValuePair<MapCategory, AdvancedSettingsRow> kv in data?.CategoryDefaults ?? new Dictionary<MapCategory, AdvancedSettingsRow>())
            {
                if (kv.Value == null)
                {
                    continue;
                }

                CategoryDefaultEntryDto entry = ToCategoryDefault(kv.Key, kv.Value);
                dto.CategoryDefaults.Add(entry);
            }

            return dto;
        }

        /// <summary>
        /// DTO 转回运行时数据。
        /// </summary>
        private static LayerOverrideStoreData FromDto(LayerOverrideStoreDto dto)
        {
            LayerOverrideStoreData data = CreateEmpty("Dto");

            foreach (LayerOverrideEntryDto item in dto?.Overrides ?? new List<LayerOverrideEntryDto>())
            {
                if (item == null || string.IsNullOrWhiteSpace(item.RawLayerName))
                {
                    continue;
                }

                data.LayerOverrides[item.RawLayerName] = ToAdvancedSettings(item);
            }

            foreach (CategoryDefaultEntryDto item in dto?.CategoryDefaults ?? new List<CategoryDefaultEntryDto>())
            {
                if (item == null)
                {
                    continue;
                }

                MapCategory category;
                if (!Enum.TryParse(item.Category, true, out category))
                {
                    continue;
                }

                data.CategoryDefaults[category] = ToAdvancedSettings(item);
            }

            return data;
        }

        /// <summary>
        /// 构建类别默认 DTO 条目。
        /// </summary>
        private static CategoryDefaultEntryDto ToCategoryDefault(MapCategory category, AdvancedSettingsRow settings)
        {
            return new CategoryDefaultEntryDto
            {
                Category = category.ToString(),
                EnableLayerOverride = settings.EnableLayerOverride,
                ApplyAsCategoryDefault = settings.ApplyAsCategoryDefault,
                DoorExpectedWidthMm = settings.DoorExpectedWidthMm,
                WallMinWallLengthMm = settings.WallMinWallLengthMm,
                WallThicknessTolMm = settings.WallThicknessTolMm,
                WallMaxWallThicknessMm = settings.WallMaxWallThicknessMm,
                WallDefaultSingleWallThicknessMm = settings.WallDefaultSingleWallThicknessMm,
                WallParallelAngleTolDeg = settings.WallParallelAngleTolDeg,
                WallEndpointMergeTolMm = settings.WallEndpointMergeTolMm,
                WallArcThicknessTolMm = settings.WallArcThicknessTolMm,
                WallHeightMm = settings.WallHeightMm,
                WallBaseOffsetMm = settings.WallBaseOffsetMm,
                WallEndpointClusterTolMm = settings.WallEndpointClusterTolMm,
                WallExtendSearchTolMm = settings.WallExtendSearchTolMm,
                WallDuplicateTolMm = settings.WallDuplicateTolMm,
                WallAngleSnapDeg = settings.WallAngleSnapDeg,
                WallEnableOrthogonalSnap = settings.WallEnableOrthogonalSnap,
                WallEnableExtendToIntersection = settings.WallEnableExtendToIntersection,
                WallEnableEndpointClustering = settings.WallEnableEndpointClustering,
                WallEnableDuplicateRemoval = settings.WallEnableDuplicateRemoval,
                WallEnableExtendCollinear = settings.WallEnableExtendCollinear,
                WallExtendCollinearTolMm = settings.WallExtendCollinearTolMm,
                WallCollinearOffsetTolMm = settings.WallCollinearOffsetTolMm,
                WallExtendProjectionTolMm = settings.WallExtendProjectionTolMm,
                WallUseDirectionalClustering = settings.WallUseDirectionalClustering,
                DoorHeightMm = settings.DoorHeightMm,
                DoorPreferHeadHeight = settings.DoorPreferHeadHeight,
                WindowHeightMm = settings.WindowHeightMm,
                WindowSillHeightMm = settings.WindowSillHeightMm,
                WindowUseSillPlusHeight = settings.WindowUseSillPlusHeight,
                IgnoreSmallerThanMm = settings.Juncture?.IgnoreSmallerThanMm ?? 0.0,
                MinJunctureWidthMm = settings.Juncture?.MinJunctureWidthMm ?? 0.0,
                IgnoreLargerThanMm = settings.Juncture?.IgnoreLargerThanMm ?? 0.0,
                MaxJunctureWidthMm = settings.Juncture?.MaxJunctureWidthMm ?? 0.0,
                ParameterMappings = ToMappings(settings.ParameterMappings)
            };
        }

        /// <summary>
        /// 构建图层覆盖 DTO 条目。
        /// </summary>
        private static LayerOverrideEntryDto ToEntry(string layer, AdvancedSettingsRow settings)
        {
            return new LayerOverrideEntryDto
            {
                RawLayerName = layer,
                EnableLayerOverride = settings.EnableLayerOverride,
                ApplyAsCategoryDefault = settings.ApplyAsCategoryDefault,
                DoorExpectedWidthMm = settings.DoorExpectedWidthMm,
                WallMinWallLengthMm = settings.WallMinWallLengthMm,
                WallThicknessTolMm = settings.WallThicknessTolMm,
                WallMaxWallThicknessMm = settings.WallMaxWallThicknessMm,
                WallDefaultSingleWallThicknessMm = settings.WallDefaultSingleWallThicknessMm,
                WallParallelAngleTolDeg = settings.WallParallelAngleTolDeg,
                WallEndpointMergeTolMm = settings.WallEndpointMergeTolMm,
                WallArcThicknessTolMm = settings.WallArcThicknessTolMm,
                WallHeightMm = settings.WallHeightMm,
                WallBaseOffsetMm = settings.WallBaseOffsetMm,
                WallEndpointClusterTolMm = settings.WallEndpointClusterTolMm,
                WallExtendSearchTolMm = settings.WallExtendSearchTolMm,
                WallDuplicateTolMm = settings.WallDuplicateTolMm,
                WallAngleSnapDeg = settings.WallAngleSnapDeg,
                WallEnableOrthogonalSnap = settings.WallEnableOrthogonalSnap,
                WallEnableExtendToIntersection = settings.WallEnableExtendToIntersection,
                WallEnableEndpointClustering = settings.WallEnableEndpointClustering,
                WallEnableDuplicateRemoval = settings.WallEnableDuplicateRemoval,
                WallEnableExtendCollinear = settings.WallEnableExtendCollinear,
                WallExtendCollinearTolMm = settings.WallExtendCollinearTolMm,
                WallCollinearOffsetTolMm = settings.WallCollinearOffsetTolMm,
                WallExtendProjectionTolMm = settings.WallExtendProjectionTolMm,
                WallUseDirectionalClustering = settings.WallUseDirectionalClustering,
                DoorHeightMm = settings.DoorHeightMm,
                DoorPreferHeadHeight = settings.DoorPreferHeadHeight,
                WindowHeightMm = settings.WindowHeightMm,
                WindowSillHeightMm = settings.WindowSillHeightMm,
                WindowUseSillPlusHeight = settings.WindowUseSillPlusHeight,
                IgnoreSmallerThanMm = settings.Juncture?.IgnoreSmallerThanMm ?? 0.0,
                MinJunctureWidthMm = settings.Juncture?.MinJunctureWidthMm ?? 0.0,
                IgnoreLargerThanMm = settings.Juncture?.IgnoreLargerThanMm ?? 0.0,
                MaxJunctureWidthMm = settings.Juncture?.MaxJunctureWidthMm ?? 0.0,
                ParameterMappings = ToMappings(settings.ParameterMappings)
            };
        }

        /// <summary>
        /// 参数映射列表转换为 DTO 列表。
        /// </summary>
        private static List<ParameterMappingDto> ToMappings(List<ParameterMapping> source)
        {
            return (source ?? new List<ParameterMapping>())
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.ParameterName))
                .Select(x => new ParameterMappingDto
                {
                    ParameterName = x.ParameterName,
                    StorageType = x.StorageType,
                    Value = x.Value == null ? null : x.Value.ToString()
                })
                .ToList();
        }

        /// <summary>
        /// 图层覆盖 DTO 转高级设置对象。
        /// </summary>
        private static AdvancedSettingsRow ToAdvancedSettings(LayerOverrideEntryDto item)
        {
            AdvancedSettingsRow settings = new AdvancedSettingsRow
            {
                EnableLayerOverride = item.EnableLayerOverride,
                ApplyAsCategoryDefault = item.ApplyAsCategoryDefault,
                DoorExpectedWidthMm = item.DoorExpectedWidthMm,
                WallMinWallLengthMm = item.WallMinWallLengthMm,
                WallThicknessTolMm = item.WallThicknessTolMm,
                WallMaxWallThicknessMm = item.WallMaxWallThicknessMm,
                WallDefaultSingleWallThicknessMm = item.WallDefaultSingleWallThicknessMm,
                WallParallelAngleTolDeg = item.WallParallelAngleTolDeg,
                WallEndpointMergeTolMm = item.WallEndpointMergeTolMm,
                WallArcThicknessTolMm = item.WallArcThicknessTolMm,
                WallHeightMm = item.WallHeightMm,
                WallBaseOffsetMm = item.WallBaseOffsetMm,
                WallEndpointClusterTolMm = item.WallEndpointClusterTolMm,
                WallExtendSearchTolMm = item.WallExtendSearchTolMm,
                WallDuplicateTolMm = item.WallDuplicateTolMm,
                WallAngleSnapDeg = item.WallAngleSnapDeg,
                WallEnableOrthogonalSnap = item.WallEnableOrthogonalSnap,
                WallEnableExtendToIntersection = item.WallEnableExtendToIntersection,
                WallEnableEndpointClustering = item.WallEnableEndpointClustering,
                WallEnableDuplicateRemoval = item.WallEnableDuplicateRemoval,
                WallEnableExtendCollinear = item.WallEnableExtendCollinear,
                WallExtendCollinearTolMm = item.WallExtendCollinearTolMm,
                WallCollinearOffsetTolMm = item.WallCollinearOffsetTolMm,
                WallExtendProjectionTolMm = item.WallExtendProjectionTolMm,
                WallUseDirectionalClustering = item.WallUseDirectionalClustering,
                DoorHeightMm = item.DoorHeightMm,
                DoorPreferHeadHeight = item.DoorPreferHeadHeight,
                WindowHeightMm = item.WindowHeightMm,
                WindowSillHeightMm = item.WindowSillHeightMm,
                WindowUseSillPlusHeight = item.WindowUseSillPlusHeight,
                Juncture = new JunctureSettings
                {
                    IgnoreSmallerThanMm = item.IgnoreSmallerThanMm,
                    MinJunctureWidthMm = item.MinJunctureWidthMm,
                    IgnoreLargerThanMm = item.IgnoreLargerThanMm,
                    MaxJunctureWidthMm = item.MaxJunctureWidthMm
                }
            };

            foreach (ParameterMappingDto m in item.ParameterMappings ?? new List<ParameterMappingDto>())
            {
                if (m == null || string.IsNullOrWhiteSpace(m.ParameterName))
                {
                    continue;
                }

                settings.ParameterMappings.Add(new ParameterMapping
                {
                    ParameterName = m.ParameterName,
                    StorageType = m.StorageType,
                    Value = m.Value
                });
            }

            return settings;
        }

        /// <summary>
        /// 类别默认 DTO 转高级设置对象。
        /// </summary>
        private static AdvancedSettingsRow ToAdvancedSettings(CategoryDefaultEntryDto item)
        {
            return ToAdvancedSettings(new LayerOverrideEntryDto
            {
                EnableLayerOverride = item.EnableLayerOverride,
                ApplyAsCategoryDefault = item.ApplyAsCategoryDefault,
                DoorExpectedWidthMm = item.DoorExpectedWidthMm,
                WallMinWallLengthMm = item.WallMinWallLengthMm,
                WallThicknessTolMm = item.WallThicknessTolMm,
                WallMaxWallThicknessMm = item.WallMaxWallThicknessMm,
                WallDefaultSingleWallThicknessMm = item.WallDefaultSingleWallThicknessMm,
                WallParallelAngleTolDeg = item.WallParallelAngleTolDeg,
                WallEndpointMergeTolMm = item.WallEndpointMergeTolMm,
                WallArcThicknessTolMm = item.WallArcThicknessTolMm,
                WallHeightMm = item.WallHeightMm,
                WallBaseOffsetMm = item.WallBaseOffsetMm,
                WallEndpointClusterTolMm = item.WallEndpointClusterTolMm,
                WallExtendSearchTolMm = item.WallExtendSearchTolMm,
                WallDuplicateTolMm = item.WallDuplicateTolMm,
                WallAngleSnapDeg = item.WallAngleSnapDeg,
                WallEnableOrthogonalSnap = item.WallEnableOrthogonalSnap,
                WallEnableExtendToIntersection = item.WallEnableExtendToIntersection,
                WallEnableEndpointClustering = item.WallEnableEndpointClustering,
                WallEnableDuplicateRemoval = item.WallEnableDuplicateRemoval,
                WallEnableExtendCollinear = item.WallEnableExtendCollinear,
                WallExtendCollinearTolMm = item.WallExtendCollinearTolMm,
                WallCollinearOffsetTolMm = item.WallCollinearOffsetTolMm,
                WallExtendProjectionTolMm = item.WallExtendProjectionTolMm,
                WallUseDirectionalClustering = item.WallUseDirectionalClustering,
                DoorHeightMm = item.DoorHeightMm,
                DoorPreferHeadHeight = item.DoorPreferHeadHeight,
                WindowHeightMm = item.WindowHeightMm,
                WindowSillHeightMm = item.WindowSillHeightMm,
                WindowUseSillPlusHeight = item.WindowUseSillPlusHeight,
                IgnoreSmallerThanMm = item.IgnoreSmallerThanMm,
                MinJunctureWidthMm = item.MinJunctureWidthMm,
                IgnoreLargerThanMm = item.IgnoreLargerThanMm,
                MaxJunctureWidthMm = item.MaxJunctureWidthMm,
                ParameterMappings = item.ParameterMappings
            });
        }

        /// <summary>
        /// 判断覆盖数据是否包含有效内容。
        /// </summary>
        private static bool HasAnyData(LayerOverrideStoreData data)
        {
            return data != null &&
                   ((data.LayerOverrides != null && data.LayerOverrides.Count > 0) ||
                    (data.CategoryDefaults != null && data.CategoryDefaults.Count > 0));
        }

        /// <summary>
        /// 创建空覆盖数据对象。
        /// </summary>
        private static LayerOverrideStoreData CreateEmpty(string source)
        {
            return new LayerOverrideStoreData
            {
                LoadSource = source,
                LayerOverrides = new Dictionary<string, AdvancedSettingsRow>(StringComparer.OrdinalIgnoreCase),
                CategoryDefaults = new Dictionary<MapCategory, AdvancedSettingsRow>()
            };
        }

        /// <summary>
        /// 获取 AppData 持久化文件路径。
        /// </summary>
        private static string GetStorePath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "CadToRevit", "HelixWizard", "Overrides", "layer_overrides.json");
        }

        /// <summary>
        /// 尝试迁移旧版覆盖文件到新结构。
        /// </summary>
        private static LayerOverrideStoreData TryMigrateLegacyOverrides()
        {
            string[] legacyCandidates = ResolveLegacyCandidates();
            foreach (string path in legacyCandidates)
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                {
                    continue;
                }

                try
                {
                    using (FileStream fs = File.OpenRead(path))
                    {
                        DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(LegacyLayerOverrideConfig));
                        LegacyLayerOverrideConfig legacy = serializer.ReadObject(fs) as LegacyLayerOverrideConfig;
                        LayerOverrideStoreData converted = ConvertLegacy(legacy);
                        if (!HasAnyData(converted))
                        {
                            continue;
                        }

                        DiagnosticRecorder.AppendDebug("[OverrideMigration] Migrated legacy overrides from " + path + ", count=" + converted.LayerOverrides.Count);
                        return converted;
                    }
                }
                catch (Exception ex)
                {
                    DiagnosticRecorder.AppendDebug("[OverrideMigration] Failed migrate from " + path + ", ex=" + ex.Message);
                }
            }

            return CreateEmpty("NoLegacy");
        }

        /// <summary>
        /// 旧版覆盖结构转换为新运行时结构。
        /// </summary>
        private static LayerOverrideStoreData ConvertLegacy(LegacyLayerOverrideConfig legacy)
        {
            LayerOverrideStoreData data = CreateEmpty("Legacy");
            foreach (LegacyLayerOverrideEntry layer in legacy?.Layers ?? new List<LegacyLayerOverrideEntry>())
            {
                if (layer == null || string.IsNullOrWhiteSpace(layer.RawLayerName))
                {
                    continue;
                }

                AdvancedSettingsRow settings = new AdvancedSettingsRow
                {
                    EnableLayerOverride = true,
                    WallMinWallLengthMm = layer.MinWallLengthMm,
                    WallEnableExtendCollinear = layer.Topology?.EnableExtendCollinear,
                    WallExtendCollinearTolMm = layer.Topology?.ExtendCollinearTolMm
                };
                data.LayerOverrides[layer.RawLayerName] = settings;
            }

            return data;
        }

        /// <summary>
        /// 解析旧版覆盖文件候选路径列表。
        /// </summary>
        private static string[] ResolveLegacyCandidates()
        {
            string dllDir = null;
            try
            {
                dllDir = Path.GetDirectoryName(typeof(LayerOverrideStoreService).Assembly.Location);
            }
            catch
            {
                dllDir = null;
            }

            return new[]
            {
                string.IsNullOrWhiteSpace(dllDir) ? null : Path.Combine(dllDir, "WallRecognitionLayerOverrides.json"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WallRecognitionLayerOverrides.json"),
                Path.Combine(Environment.CurrentDirectory, "WallRecognitionLayerOverrides.json")
            };
        }

        /// <summary>
        /// 深拷贝高级设置对象，避免引用共享。
        /// </summary>
        private static AdvancedSettingsRow CloneSettings(AdvancedSettingsRow source)
        {
            AdvancedSettingsRow target = new AdvancedSettingsRow();
            if (source == null)
            {
                return target;
            }

            target.EnableLayerOverride = source.EnableLayerOverride;
            target.ApplyAsCategoryDefault = source.ApplyAsCategoryDefault;
            target.DoorExpectedWidthMm = source.DoorExpectedWidthMm;
            target.WallMinWallLengthMm = source.WallMinWallLengthMm;
            target.WallThicknessTolMm = source.WallThicknessTolMm;
            target.WallMaxWallThicknessMm = source.WallMaxWallThicknessMm;
            target.WallDefaultSingleWallThicknessMm = source.WallDefaultSingleWallThicknessMm;
            target.WallParallelAngleTolDeg = source.WallParallelAngleTolDeg;
            target.WallEndpointMergeTolMm = source.WallEndpointMergeTolMm;
            target.WallArcThicknessTolMm = source.WallArcThicknessTolMm;
            target.WallHeightMm = source.WallHeightMm;
            target.WallBaseOffsetMm = source.WallBaseOffsetMm;
            target.WallEndpointClusterTolMm = source.WallEndpointClusterTolMm;
            target.WallExtendSearchTolMm = source.WallExtendSearchTolMm;
            target.WallDuplicateTolMm = source.WallDuplicateTolMm;
            target.WallAngleSnapDeg = source.WallAngleSnapDeg;
            target.WallEnableOrthogonalSnap = source.WallEnableOrthogonalSnap;
            target.WallEnableExtendToIntersection = source.WallEnableExtendToIntersection;
            target.WallEnableEndpointClustering = source.WallEnableEndpointClustering;
            target.WallEnableDuplicateRemoval = source.WallEnableDuplicateRemoval;
            target.WallEnableExtendCollinear = source.WallEnableExtendCollinear;
            target.WallExtendCollinearTolMm = source.WallExtendCollinearTolMm;
            target.WallCollinearOffsetTolMm = source.WallCollinearOffsetTolMm;
            target.WallExtendProjectionTolMm = source.WallExtendProjectionTolMm;
            target.WallUseDirectionalClustering = source.WallUseDirectionalClustering;
            target.DoorHeightMm = source.DoorHeightMm;
            target.DoorPreferHeadHeight = source.DoorPreferHeadHeight;
            target.WindowHeightMm = source.WindowHeightMm;
            target.WindowSillHeightMm = source.WindowSillHeightMm;
            target.WindowUseSillPlusHeight = source.WindowUseSillPlusHeight;
            target.Juncture = new JunctureSettings
            {
                IgnoreSmallerThanMm = source.Juncture?.IgnoreSmallerThanMm ?? 0.0,
                MinJunctureWidthMm = source.Juncture?.MinJunctureWidthMm ?? 0.0,
                IgnoreLargerThanMm = source.Juncture?.IgnoreLargerThanMm ?? 0.0,
                MaxJunctureWidthMm = source.Juncture?.MaxJunctureWidthMm ?? 0.0
            };

            foreach (ParameterMapping mapping in source.ParameterMappings ?? new List<ParameterMapping>())
            {
                if (mapping == null)
                {
                    continue;
                }

                target.ParameterMappings.Add(new ParameterMapping
                {
                    ParameterName = mapping.ParameterName,
                    StorageType = mapping.StorageType,
                    Value = mapping.Value
                });
            }

            return target;
        }
    }

    [DataContract]
    internal sealed class LayerOverrideStoreDto
    {
        [DataMember(Name = "Version")]
        public int Version { get; set; } = 1;

        [DataMember(Name = "UpdatedAt")]
        public string UpdatedAt { get; set; }

        [DataMember(Name = "Overrides")]
        public List<LayerOverrideEntryDto> Overrides { get; set; } = new List<LayerOverrideEntryDto>();

        [DataMember(Name = "CategoryDefaults")]
        public List<CategoryDefaultEntryDto> CategoryDefaults { get; set; } = new List<CategoryDefaultEntryDto>();
    }

    [DataContract]
    internal sealed class LayerOverrideEntryDto
    {
        [DataMember(Name = "RawLayerName")]
        public string RawLayerName { get; set; }

        [DataMember(Name = "EnableLayerOverride")]
        public bool EnableLayerOverride { get; set; }

        [DataMember(Name = "ApplyAsCategoryDefault")]
        public bool ApplyAsCategoryDefault { get; set; }

        [DataMember(Name = "DoorExpectedWidthMm")]
        public double? DoorExpectedWidthMm { get; set; }

        [DataMember(Name = "WallMinWallLengthMm")]
        public double? WallMinWallLengthMm { get; set; }

        [DataMember(Name = "WallThicknessTolMm")]
        public double? WallThicknessTolMm { get; set; }

        [DataMember(Name = "WallMaxWallThicknessMm")]
        public double? WallMaxWallThicknessMm { get; set; }

        [DataMember(Name = "WallDefaultSingleWallThicknessMm")]
        public double? WallDefaultSingleWallThicknessMm { get; set; }

        [DataMember(Name = "WallParallelAngleTolDeg")]
        public double? WallParallelAngleTolDeg { get; set; }

        [DataMember(Name = "WallEndpointMergeTolMm")]
        public double? WallEndpointMergeTolMm { get; set; }

        [DataMember(Name = "WallArcThicknessTolMm")]
        public double? WallArcThicknessTolMm { get; set; }

        [DataMember(Name = "WallHeightMm")]
        public double? WallHeightMm { get; set; }

        [DataMember(Name = "WallBaseOffsetMm")]
        public double? WallBaseOffsetMm { get; set; }

        [DataMember(Name = "WallEndpointClusterTolMm")]
        public double? WallEndpointClusterTolMm { get; set; }

        [DataMember(Name = "WallExtendSearchTolMm")]
        public double? WallExtendSearchTolMm { get; set; }

        [DataMember(Name = "WallDuplicateTolMm")]
        public double? WallDuplicateTolMm { get; set; }

        [DataMember(Name = "WallAngleSnapDeg")]
        public double? WallAngleSnapDeg { get; set; }

        [DataMember(Name = "WallEnableOrthogonalSnap")]
        public bool? WallEnableOrthogonalSnap { get; set; }

        [DataMember(Name = "WallEnableExtendToIntersection")]
        public bool? WallEnableExtendToIntersection { get; set; }

        [DataMember(Name = "WallEnableEndpointClustering")]
        public bool? WallEnableEndpointClustering { get; set; }

        [DataMember(Name = "WallEnableDuplicateRemoval")]
        public bool? WallEnableDuplicateRemoval { get; set; }

        [DataMember(Name = "WallEnableExtendCollinear")]
        public bool? WallEnableExtendCollinear { get; set; }

        [DataMember(Name = "WallExtendCollinearTolMm")]
        public double? WallExtendCollinearTolMm { get; set; }

        [DataMember(Name = "WallCollinearOffsetTolMm")]
        public double? WallCollinearOffsetTolMm { get; set; }

        [DataMember(Name = "WallExtendProjectionTolMm")]
        public double? WallExtendProjectionTolMm { get; set; }

        [DataMember(Name = "WallUseDirectionalClustering")]
        public bool? WallUseDirectionalClustering { get; set; }

        [DataMember(Name = "DoorHeightMm")]
        public double? DoorHeightMm { get; set; }

        [DataMember(Name = "DoorPreferHeadHeight")]
        public bool? DoorPreferHeadHeight { get; set; }

        [DataMember(Name = "WindowHeightMm")]
        public double? WindowHeightMm { get; set; }

        [DataMember(Name = "WindowSillHeightMm")]
        public double? WindowSillHeightMm { get; set; }

        [DataMember(Name = "WindowUseSillPlusHeight")]
        public bool? WindowUseSillPlusHeight { get; set; }

        [DataMember(Name = "IgnoreSmallerThanMm")]
        public double IgnoreSmallerThanMm { get; set; }

        [DataMember(Name = "MinJunctureWidthMm")]
        public double MinJunctureWidthMm { get; set; }

        [DataMember(Name = "IgnoreLargerThanMm")]
        public double IgnoreLargerThanMm { get; set; }

        [DataMember(Name = "MaxJunctureWidthMm")]
        public double MaxJunctureWidthMm { get; set; }

        [DataMember(Name = "ParameterMappings")]
        public List<ParameterMappingDto> ParameterMappings { get; set; } = new List<ParameterMappingDto>();
    }

    [DataContract]
    internal sealed class CategoryDefaultEntryDto
    {
        [DataMember(Name = "Category")]
        public string Category { get; set; }

        [DataMember(Name = "EnableLayerOverride")]
        public bool EnableLayerOverride { get; set; }

        [DataMember(Name = "ApplyAsCategoryDefault")]
        public bool ApplyAsCategoryDefault { get; set; }

        [DataMember(Name = "DoorExpectedWidthMm")]
        public double? DoorExpectedWidthMm { get; set; }

        [DataMember(Name = "WallMinWallLengthMm")]
        public double? WallMinWallLengthMm { get; set; }

        [DataMember(Name = "WallThicknessTolMm")]
        public double? WallThicknessTolMm { get; set; }

        [DataMember(Name = "WallMaxWallThicknessMm")]
        public double? WallMaxWallThicknessMm { get; set; }

        [DataMember(Name = "WallDefaultSingleWallThicknessMm")]
        public double? WallDefaultSingleWallThicknessMm { get; set; }

        [DataMember(Name = "WallParallelAngleTolDeg")]
        public double? WallParallelAngleTolDeg { get; set; }

        [DataMember(Name = "WallEndpointMergeTolMm")]
        public double? WallEndpointMergeTolMm { get; set; }

        [DataMember(Name = "WallArcThicknessTolMm")]
        public double? WallArcThicknessTolMm { get; set; }

        [DataMember(Name = "WallHeightMm")]
        public double? WallHeightMm { get; set; }

        [DataMember(Name = "WallBaseOffsetMm")]
        public double? WallBaseOffsetMm { get; set; }

        [DataMember(Name = "WallEndpointClusterTolMm")]
        public double? WallEndpointClusterTolMm { get; set; }

        [DataMember(Name = "WallExtendSearchTolMm")]
        public double? WallExtendSearchTolMm { get; set; }

        [DataMember(Name = "WallDuplicateTolMm")]
        public double? WallDuplicateTolMm { get; set; }

        [DataMember(Name = "WallAngleSnapDeg")]
        public double? WallAngleSnapDeg { get; set; }

        [DataMember(Name = "WallEnableOrthogonalSnap")]
        public bool? WallEnableOrthogonalSnap { get; set; }

        [DataMember(Name = "WallEnableExtendToIntersection")]
        public bool? WallEnableExtendToIntersection { get; set; }

        [DataMember(Name = "WallEnableEndpointClustering")]
        public bool? WallEnableEndpointClustering { get; set; }

        [DataMember(Name = "WallEnableDuplicateRemoval")]
        public bool? WallEnableDuplicateRemoval { get; set; }

        [DataMember(Name = "WallEnableExtendCollinear")]
        public bool? WallEnableExtendCollinear { get; set; }

        [DataMember(Name = "WallExtendCollinearTolMm")]
        public double? WallExtendCollinearTolMm { get; set; }

        [DataMember(Name = "WallCollinearOffsetTolMm")]
        public double? WallCollinearOffsetTolMm { get; set; }

        [DataMember(Name = "WallExtendProjectionTolMm")]
        public double? WallExtendProjectionTolMm { get; set; }

        [DataMember(Name = "WallUseDirectionalClustering")]
        public bool? WallUseDirectionalClustering { get; set; }

        [DataMember(Name = "DoorHeightMm")]
        public double? DoorHeightMm { get; set; }

        [DataMember(Name = "DoorPreferHeadHeight")]
        public bool? DoorPreferHeadHeight { get; set; }

        [DataMember(Name = "WindowHeightMm")]
        public double? WindowHeightMm { get; set; }

        [DataMember(Name = "WindowSillHeightMm")]
        public double? WindowSillHeightMm { get; set; }

        [DataMember(Name = "WindowUseSillPlusHeight")]
        public bool? WindowUseSillPlusHeight { get; set; }

        [DataMember(Name = "IgnoreSmallerThanMm")]
        public double IgnoreSmallerThanMm { get; set; }

        [DataMember(Name = "MinJunctureWidthMm")]
        public double MinJunctureWidthMm { get; set; }

        [DataMember(Name = "IgnoreLargerThanMm")]
        public double IgnoreLargerThanMm { get; set; }

        [DataMember(Name = "MaxJunctureWidthMm")]
        public double MaxJunctureWidthMm { get; set; }

        [DataMember(Name = "ParameterMappings")]
        public List<ParameterMappingDto> ParameterMappings { get; set; } = new List<ParameterMappingDto>();
    }

    [DataContract]
    internal sealed class ParameterMappingDto
    {
        [DataMember(Name = "ParameterName")]
        public string ParameterName { get; set; }

        [DataMember(Name = "StorageType")]
        public string StorageType { get; set; }

        [DataMember(Name = "Value")]
        public string Value { get; set; }
    }

    [DataContract]
    internal sealed class LegacyLayerOverrideConfig
    {
        [DataMember(Name = "Layers")]
        public List<LegacyLayerOverrideEntry> Layers { get; set; } = new List<LegacyLayerOverrideEntry>();
    }

    [DataContract]
    internal sealed class LegacyLayerOverrideEntry
    {
        [DataMember(Name = "RawLayerName")]
        public string RawLayerName { get; set; }

        [DataMember(Name = "MinWallLengthMm")]
        public double? MinWallLengthMm { get; set; }

        [DataMember(Name = "Topology")]
        public LegacyTopologyOverride Topology { get; set; }
    }

    [DataContract]
    internal sealed class LegacyTopologyOverride
    {
        [DataMember(Name = "EnableExtendCollinear")]
        public bool? EnableExtendCollinear { get; set; }

        [DataMember(Name = "ExtendCollinearTolMm")]
        public double? ExtendCollinearTolMm { get; set; }
    }
}
