using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using CadToRevit.Models.Mapping;
using CadToRevit.Services.Diagnostics;

namespace CadToRevit.Services
{
    public static class WizardStateStoreService
    {
        private static readonly Guid SchemaGuid = new Guid("1A3CB331-6374-4BEA-8CA6-2D7B95D8A5F1");
        private const string SchemaName = "CadToRevitWizardStateStore";
        private const string FieldName = "JsonPayload";

        public static bool TryLoad(Document doc, string contextSignature, out List<MapRow> mapRows)
        {
            mapRows = new List<MapRow>();
            if (doc == null)
            {
                return false;
            }

            try
            {
                WizardStateDto fileDto = TryLoadFromFile(doc);
                if (TryResolveDto(fileDto, contextSignature, out mapRows))
                {
                    return true;
                }

                if (doc.ProjectInformation == null)
                {
                    return false;
                }

                Schema schema = Schema.Lookup(SchemaGuid);
                if (schema == null)
                {
                    return false;
                }

                Entity entity = doc.ProjectInformation.GetEntity(schema);
                if (!entity.IsValid())
                {
                    return false;
                }

                Field field = schema.GetField(FieldName);
                if (field == null)
                {
                    return false;
                }

                string payload = entity.Get<string>(field);
                WizardStateDto dto = Deserialize(payload);
                if (!TryResolveDto(dto, contextSignature, out mapRows))
                {
                    return false;
                }

                TryWriteToFile(doc, dto);
                return true;
            }
            catch (Exception ex)
            {
                DiagnosticRecorder.AppendDebug("[WizardStateStore] Load failed: " + ex.Message);
                return false;
            }
        }

        public static void Save(Document doc, string contextSignature, IEnumerable<MapRow> mapRows)
        {
            if (doc == null)
            {
                return;
            }

            try
            {
                WizardStateDto dto = ToDto(contextSignature, mapRows);
                string payload = Serialize(dto);
                TryWriteToFile(doc, dto);

                if (doc.ProjectInformation == null)
                {
                    return;
                }

                Action write = () =>
                {
                    Schema schema = EnsureSchema();
                    if (schema == null)
                    {
                        return;
                    }

                    Field field = schema.GetField(FieldName);
                    if (field == null)
                    {
                        return;
                    }

                    Entity entity = new Entity(schema);
                    entity.Set(field, payload ?? string.Empty);
                    doc.ProjectInformation.SetEntity(entity);
                };

                if (doc.IsModifiable)
                {
                    write();
                    return;
                }

                using (Transaction tx = new Transaction(doc, "CadToRevit Save Wizard State"))
                {
                    tx.Start();
                    write();
                    tx.Commit();
                }
            }
            catch (Exception ex)
            {
                DiagnosticRecorder.AppendDebug("[WizardStateStore] Save failed: " + ex.Message);
            }
        }

        public static void Clear(Document doc)
        {
            Save(doc, string.Empty, new List<MapRow>());
        }

        public static void Clear(Document doc, string contextSignature)
        {
            Save(doc, contextSignature, new List<MapRow>());
        }

        private static bool TryResolveDto(WizardStateDto dto, string contextSignature, out List<MapRow> mapRows)
        {
            mapRows = new List<MapRow>();
            if (dto == null)
            {
                return false;
            }

            mapRows = FromDto(dto);
            if (mapRows.Count > 0)
            {
                return true;
            }

            string savedContext = dto.ContextSignature ?? string.Empty;
            string currentContext = contextSignature ?? string.Empty;
            return string.Equals(savedContext, currentContext, StringComparison.OrdinalIgnoreCase);
        }

        private static WizardStateDto TryLoadFromFile(Document doc)
        {
            try
            {
                string path = GetStorePath(doc);
                if (!File.Exists(path))
                {
                    return null;
                }

                string payload = File.ReadAllText(path);
                return Deserialize(payload);
            }
            catch
            {
                return null;
            }
        }

        private static void TryWriteToFile(Document doc, WizardStateDto dto)
        {
            try
            {
                string path = GetStorePath(doc);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllText(path, Serialize(dto));
            }
            catch
            {
            }
        }

        private static string GetStorePath(Document doc)
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string root = Path.Combine(appData, "CadToRevit", "HelixWizard", "wizard_state");
            string path = doc != null ? (doc.PathName ?? string.Empty) : string.Empty;
            string title = doc != null ? (doc.Title ?? string.Empty) : string.Empty;
            string key = string.IsNullOrWhiteSpace(path) ? title : path;
            if (string.IsNullOrWhiteSpace(key))
            {
                key = "unsaved_project";
            }

            foreach (char c in Path.GetInvalidFileNameChars())
            {
                key = key.Replace(c, '_');
            }

            return Path.Combine(root, key + ".json");
        }

        private static Schema EnsureSchema()
        {
            Schema schema = Schema.Lookup(SchemaGuid);
            if (schema != null)
            {
                return schema;
            }

            SchemaBuilder builder = new SchemaBuilder(SchemaGuid);
            builder.SetSchemaName(SchemaName);
            builder.SetReadAccessLevel(AccessLevel.Public);
            builder.SetWriteAccessLevel(AccessLevel.Public);
            builder.SetVendorId("EMSD");
            builder.AddSimpleField(FieldName, typeof(string));
            return builder.Finish();
        }

        private static string Serialize(WizardStateDto dto)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(WizardStateDto));
                serializer.WriteObject(ms, dto ?? new WizardStateDto());
                ms.Position = 0;
                using (StreamReader reader = new StreamReader(ms))
                {
                    return reader.ReadToEnd();
                }
            }
        }

        private static WizardStateDto Deserialize(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            try
            {
                using (MemoryStream ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)))
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(WizardStateDto));
                    return serializer.ReadObject(ms) as WizardStateDto;
                }
            }
            catch
            {
                return null;
            }
        }

        private static WizardStateDto ToDto(string contextSignature, IEnumerable<MapRow> mapRows)
        {
            WizardStateDto dto = new WizardStateDto
            {
                SchemaVersion = 1,
                SavedAtUtc = DateTime.UtcNow.ToString("o"),
                ContextSignature = contextSignature ?? string.Empty
            };

            foreach (MapRow row in mapRows ?? Enumerable.Empty<MapRow>())
            {
                if (row == null || string.IsNullOrWhiteSpace(row.RawLayerName))
                {
                    continue;
                }

                dto.MapRows.Add(new MapRowDto
                {
                    RawLayerName = row.RawLayerName,
                    Category = row.Category.ToString(),
                    RevitTypeName = row.RevitTypeName,
                    ExpectedWidthMm = row.ExpectedWidthMm,
                    Settings = ToSettingsDto(row.Settings)
                });
            }

            return dto;
        }

        private static List<MapRow> FromDto(WizardStateDto dto)
        {
            List<MapRow> rows = new List<MapRow>();
            foreach (MapRowDto item in dto?.MapRows ?? new List<MapRowDto>())
            {
                if (item == null || string.IsNullOrWhiteSpace(item.RawLayerName))
                {
                    continue;
                }

                MapCategory category;
                if (!Enum.TryParse(item.Category ?? string.Empty, true, out category))
                {
                    category = MapCategory.Walls;
                }

                rows.Add(new MapRow
                {
                    RawLayerName = item.RawLayerName,
                    Category = category,
                    RevitTypeName = item.RevitTypeName,
                    ExpectedWidthMm = item.ExpectedWidthMm,
                    Settings = FromSettingsDto(item.Settings)
                });
            }

            return rows;
        }

        private static AdvancedSettingsDto ToSettingsDto(AdvancedSettingsRow settings)
        {
            AdvancedSettingsRow s = settings ?? new AdvancedSettingsRow();
            AdvancedSettingsDto dto = new AdvancedSettingsDto
            {
                EnableLayerOverride = s.EnableLayerOverride,
                ApplyAsCategoryDefault = s.ApplyAsCategoryDefault,
                DoorExpectedWidthMm = s.DoorExpectedWidthMm,
                WallMinWallLengthMm = s.WallMinWallLengthMm,
                WallThicknessTolMm = s.WallThicknessTolMm,
                WallMaxWallThicknessMm = s.WallMaxWallThicknessMm,
                WallDefaultSingleWallThicknessMm = s.WallDefaultSingleWallThicknessMm,
                WallParallelAngleTolDeg = s.WallParallelAngleTolDeg,
                WallEndpointMergeTolMm = s.WallEndpointMergeTolMm,
                WallArcThicknessTolMm = s.WallArcThicknessTolMm,
                WallHeightMm = s.WallHeightMm,
                WallBaseOffsetMm = s.WallBaseOffsetMm,
                WallEnableExtendCollinear = s.WallEnableExtendCollinear,
                WallExtendCollinearTolMm = s.WallExtendCollinearTolMm,
                WallEndpointClusterTolMm = s.WallEndpointClusterTolMm,
                WallExtendSearchTolMm = s.WallExtendSearchTolMm,
                WallDuplicateTolMm = s.WallDuplicateTolMm,
                WallAngleSnapDeg = s.WallAngleSnapDeg,
                WallEnableOrthogonalSnap = s.WallEnableOrthogonalSnap,
                WallEnableExtendToIntersection = s.WallEnableExtendToIntersection,
                WallEnableEndpointClustering = s.WallEnableEndpointClustering,
                WallEnableDuplicateRemoval = s.WallEnableDuplicateRemoval,
                WallCollinearOffsetTolMm = s.WallCollinearOffsetTolMm,
                WallExtendProjectionTolMm = s.WallExtendProjectionTolMm,
                WallUseDirectionalClustering = s.WallUseDirectionalClustering,
                DoorHeightMm = s.DoorHeightMm,
                DoorPreferHeadHeight = s.DoorPreferHeadHeight,
                WindowHeightMm = s.WindowHeightMm,
                WindowSillHeightMm = s.WindowSillHeightMm,
                WindowUseSillPlusHeight = s.WindowUseSillPlusHeight,
                Juncture = new JunctureDto
                {
                    IgnoreSmallerThanMm = s.Juncture != null ? s.Juncture.IgnoreSmallerThanMm : 0.0,
                    MinJunctureWidthMm = s.Juncture != null ? s.Juncture.MinJunctureWidthMm : 0.0,
                    IgnoreLargerThanMm = s.Juncture != null ? s.Juncture.IgnoreLargerThanMm : 0.0,
                    MaxJunctureWidthMm = s.Juncture != null ? s.Juncture.MaxJunctureWidthMm : 0.0
                }
            };

            foreach (ParameterMapping mapping in s.ParameterMappings ?? new List<ParameterMapping>())
            {
                if (mapping == null)
                {
                    continue;
                }

                dto.ParameterMappings.Add(new ParameterMappingDto
                {
                    ParameterName = mapping.ParameterName,
                    StorageType = mapping.StorageType,
                    Value = mapping.Value == null ? string.Empty : mapping.Value.ToString()
                });
            }

            return dto;
        }

        private static AdvancedSettingsRow FromSettingsDto(AdvancedSettingsDto dto)
        {
            if (dto == null)
            {
                return new AdvancedSettingsRow();
            }

            AdvancedSettingsRow s = new AdvancedSettingsRow
            {
                EnableLayerOverride = dto.EnableLayerOverride,
                ApplyAsCategoryDefault = dto.ApplyAsCategoryDefault,
                DoorExpectedWidthMm = dto.DoorExpectedWidthMm,
                WallMinWallLengthMm = dto.WallMinWallLengthMm,
                WallThicknessTolMm = dto.WallThicknessTolMm,
                WallMaxWallThicknessMm = dto.WallMaxWallThicknessMm,
                WallDefaultSingleWallThicknessMm = dto.WallDefaultSingleWallThicknessMm,
                WallParallelAngleTolDeg = dto.WallParallelAngleTolDeg,
                WallEndpointMergeTolMm = dto.WallEndpointMergeTolMm,
                WallArcThicknessTolMm = dto.WallArcThicknessTolMm,
                WallHeightMm = dto.WallHeightMm,
                WallBaseOffsetMm = dto.WallBaseOffsetMm,
                WallEnableExtendCollinear = dto.WallEnableExtendCollinear,
                WallExtendCollinearTolMm = dto.WallExtendCollinearTolMm,
                WallEndpointClusterTolMm = dto.WallEndpointClusterTolMm,
                WallExtendSearchTolMm = dto.WallExtendSearchTolMm,
                WallDuplicateTolMm = dto.WallDuplicateTolMm,
                WallAngleSnapDeg = dto.WallAngleSnapDeg,
                WallEnableOrthogonalSnap = dto.WallEnableOrthogonalSnap,
                WallEnableExtendToIntersection = dto.WallEnableExtendToIntersection,
                WallEnableEndpointClustering = dto.WallEnableEndpointClustering,
                WallEnableDuplicateRemoval = dto.WallEnableDuplicateRemoval,
                WallCollinearOffsetTolMm = dto.WallCollinearOffsetTolMm,
                WallExtendProjectionTolMm = dto.WallExtendProjectionTolMm,
                WallUseDirectionalClustering = dto.WallUseDirectionalClustering,
                DoorHeightMm = dto.DoorHeightMm,
                DoorPreferHeadHeight = dto.DoorPreferHeadHeight,
                WindowHeightMm = dto.WindowHeightMm,
                WindowSillHeightMm = dto.WindowSillHeightMm,
                WindowUseSillPlusHeight = dto.WindowUseSillPlusHeight,
                Juncture = new JunctureSettings
                {
                    IgnoreSmallerThanMm = dto.Juncture != null ? dto.Juncture.IgnoreSmallerThanMm : 0.0,
                    MinJunctureWidthMm = dto.Juncture != null ? dto.Juncture.MinJunctureWidthMm : 0.0,
                    IgnoreLargerThanMm = dto.Juncture != null ? dto.Juncture.IgnoreLargerThanMm : 0.0,
                    MaxJunctureWidthMm = dto.Juncture != null ? dto.Juncture.MaxJunctureWidthMm : 0.0
                }
            };

            foreach (ParameterMappingDto p in dto.ParameterMappings ?? new List<ParameterMappingDto>())
            {
                if (p == null || string.IsNullOrWhiteSpace(p.ParameterName))
                {
                    continue;
                }

                s.ParameterMappings.Add(new ParameterMapping
                {
                    ParameterName = p.ParameterName,
                    StorageType = p.StorageType,
                    Value = p.Value
                });
            }

            return s;
        }

        [DataContract]
        private sealed class WizardStateDto
        {
            [DataMember(Name = "SchemaVersion")]
            public int SchemaVersion { get; set; }

            [DataMember(Name = "SavedAtUtc")]
            public string SavedAtUtc { get; set; }

            [DataMember(Name = "ContextSignature")]
            public string ContextSignature { get; set; }

            [DataMember(Name = "MapRows")]
            public List<MapRowDto> MapRows { get; set; } = new List<MapRowDto>();
        }

        [DataContract]
        private sealed class MapRowDto
        {
            [DataMember(Name = "RawLayerName")]
            public string RawLayerName { get; set; }

            [DataMember(Name = "Category")]
            public string Category { get; set; }

            [DataMember(Name = "RevitTypeName")]
            public string RevitTypeName { get; set; }

            [DataMember(Name = "ExpectedWidthMm")]
            public double? ExpectedWidthMm { get; set; }

            [DataMember(Name = "Settings")]
            public AdvancedSettingsDto Settings { get; set; } = new AdvancedSettingsDto();
        }

        [DataContract]
        private sealed class AdvancedSettingsDto
        {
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
            [DataMember(Name = "WallEnableExtendCollinear")]
            public bool? WallEnableExtendCollinear { get; set; }
            [DataMember(Name = "WallExtendCollinearTolMm")]
            public double? WallExtendCollinearTolMm { get; set; }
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
            [DataMember(Name = "Juncture")]
            public JunctureDto Juncture { get; set; } = new JunctureDto();
            [DataMember(Name = "ParameterMappings")]
            public List<ParameterMappingDto> ParameterMappings { get; set; } = new List<ParameterMappingDto>();
        }

        [DataContract]
        private sealed class JunctureDto
        {
            [DataMember(Name = "IgnoreSmallerThanMm")]
            public double IgnoreSmallerThanMm { get; set; }
            [DataMember(Name = "MinJunctureWidthMm")]
            public double MinJunctureWidthMm { get; set; }
            [DataMember(Name = "IgnoreLargerThanMm")]
            public double IgnoreLargerThanMm { get; set; }
            [DataMember(Name = "MaxJunctureWidthMm")]
            public double MaxJunctureWidthMm { get; set; }
        }

        [DataContract]
        private sealed class ParameterMappingDto
        {
            [DataMember(Name = "ParameterName")]
            public string ParameterName { get; set; }
            [DataMember(Name = "StorageType")]
            public string StorageType { get; set; }
            [DataMember(Name = "Value")]
            public string Value { get; set; }
        }
    }
}
