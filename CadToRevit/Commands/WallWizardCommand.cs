using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CadToRevit.Models;
using CadToRevit.Models.Cad;
using CadToRevit.Models.Mapping;
using CadToRevit.Models.Scoring;
using CadToRevit.Models.Units;
using CadToRevit.Services;
using CadToRevit.Services.Cad;
using CadToRevit.Services.Columns;
using CadToRevit.Services.Diagnostics;
using CadToRevit.Services.Join;
using CadToRevit.Services.Preview;
using CadToRevit.Services.Scoring;
using CadToRevit.Services.Units;
using CadToRevit.UI;

namespace CadToRevit.Commands
{
    [Transaction(TransactionMode.Manual)]
    /// <summary>
    /// M9-3 主命令：驱动向导交互、识别分析、元素创建和统计输出。
    /// </summary>
    public class WallWizardCommand : IExternalCommand
    {
        private const double DefaultWallHeightMm = 3000.0;

        /// <summary>
        /// Revit 外部命令执行入口。
        /// </summary>
        public Result Execute(
            ExternalCommandData commandData,
            ref string message,
            ElementSet elements)
        {
            UIDocument uiDoc = commandData.Application.ActiveUIDocument;
            Document doc = uiDoc.Document;
            List<ImportInstance> allImports = GetAllImportInstances(doc);
            if (allImports.Count == 0)
            {
                TaskDialog.Show("M9-3", "No CAD Link (ImportInstance) found.");
                return Result.Cancelled;
            }

            List<Level> levels = GetAllLevels(doc);
            List<WallType> wallTypes = GetBasicWallTypes(doc);
            List<string> columnTypeNames = GetFamilySymbolTypeNames(doc, BuiltInCategory.OST_StructuralColumns);
            List<string> doorTypeNames = GetFamilySymbolTypeNames(doc, BuiltInCategory.OST_Doors);
            List<string> windowTypeNames = GetFamilySymbolTypeNames(doc, BuiltInCategory.OST_Windows);
            List<ParameterOption> parameterOptions = BuildWallParameterOptions(doc, wallTypes);
            if (levels.Count == 0 || wallTypes.Count == 0)
            {
                TaskDialog.Show("M9-3", "No level or wall type available.");
                return Result.Cancelled;
            }

            ImportInstance selectedImport = GetSelectedImportInstance(uiDoc) ?? allImports.First();
            ElementId selectedDwgId = selectedImport.Id;
            ElementId selectedLevelId = ResolveDefaultLevelId(doc, levels);
            SourceUnit selectedUnit = SourceUnit.Auto;
            bool joinWallsAfterCreate = true;
            List<MapRow> mapRows = new List<MapRow>();
            VerticalDimensionSettings verticalSettings = VerticalDimensionStoreService.Load(doc);
            string initContextSignature = WizardSessionCache.BuildContextSignature(selectedDwgId, selectedLevelId, selectedUnit);
            List<MapRow> cachedRows;
            if (WizardSessionCache.TryLoad(doc, initContextSignature, out cachedRows))
            {
                mapRows = DeduplicateMapRows(cachedRows);
            }
            else
            {
                List<MapRow> persistedRows;
                if (WizardStateStoreService.TryLoad(doc, initContextSignature, out persistedRows) && persistedRows.Count > 0)
                {
                    mapRows = DeduplicateMapRows(persistedRows);
                }
            }

            while (true)
            {
                ImportInstance activeImport = doc.GetElement(selectedDwgId) as ImportInstance;
                if (activeImport == null)
                {
                    activeImport = allImports.First();
                    selectedDwgId = activeImport.Id;
                }

                UnitContext unitContext;
                CadDataset scaled;
                List<WallLayerCandidate> candidates;
                BuildAnalyzeContext(doc, activeImport, selectedUnit, out unitContext, out scaled, out candidates);
                if (scaled == null || scaled.Segments.Count == 0)
                {
                    TaskDialog.Show("M9-3", "No segments found from CAD geometry.");
                    return Result.Cancelled;
                }

                List<string> layerOptions = BuildLayerOptions(candidates, scaled);

                using (CadToRevitHelixForm form = new CadToRevitHelixForm(
                    allImports,
                    selectedDwgId,
                    levels,
                    selectedLevelId,
                    selectedUnit,
                    wallTypes.Select(x => x.Name),
                    columnTypeNames,
                    doorTypeNames,
                    windowTypeNames,
                    parameterOptions,
                    layerOptions,
                    mapRows,
                    joinWallsAfterCreate,
                    verticalSettings))
                {
                    System.Windows.Forms.DialogResult dialogResult = form.ShowDialog();
                    selectedDwgId = form.SelectedDwgId;
                    selectedLevelId = form.SelectedLevelId;
                    selectedUnit = form.SelectedUnit;
                    joinWallsAfterCreate = form.JoinWallsAfterCreate;
                    mapRows = DeduplicateMapRows(form.GetMapRows());
                    verticalSettings = form.VerticalSettings;
                    string contextSignature = WizardSessionCache.BuildContextSignature(selectedDwgId, selectedLevelId, selectedUnit);
                    if (mapRows.Count == 0)
                    {
                        WizardSessionCache.Save(doc, contextSignature, new List<MapRow>());
                        WizardStateStoreService.Save(doc, contextSignature, new List<MapRow>());
                        LayerOverrideStoreService.Save(doc, new List<MapRow>());
                    }
                    else
                    {
                        WizardSessionCache.Save(doc, contextSignature, mapRows);
                        WizardStateStoreService.Save(doc, contextSignature, mapRows);
                        LayerOverrideStoreService.Save(doc, mapRows);
                    }

                    VerticalDimensionStoreService.Save(doc, verticalSettings);

                    if (dialogResult != System.Windows.Forms.DialogResult.OK || form.Action == HelixWizardAction.Cancel)
                    {
                        return Result.Cancelled;
                    }

                    if (form.Action == HelixWizardAction.Analyze)
                    {
                        continue;
                    }

                    if (form.Action == HelixWizardAction.Preview)
                    {
                        HashSet<string> previewLayers = form.GetPreviewRawLayers();
                        if (previewLayers.Count == 0)
                        {
                            TaskDialog.Show("M9-3", "Please select at least one layer in Map Board.");
                            continue;
                        }

                        PreviewService.ShowLayerSegments(doc, uiDoc.ActiveView, scaled, previewLayers);
                        continue;
                    }

                    if (form.Action == HelixWizardAction.CreateElements)
                    {
                        PreviewService.Clear(doc);
                        int created;
                        int joined;
                        int totalCenterlines;
                        List<string> failures;
                        List<WallRecognitionResult> recognizeDetails;
                        DoorCreateResult doorSummary;
                        WindowCreateResult windowSummary;
                        CreateElementsByMapRows(
                            doc,
                            scaled,
                            mapRows,
                            wallTypes,
                            levels,
                            selectedLevelId,
                            selectedDwgId,
                            joinWallsAfterCreate,
                            verticalSettings,
                            out created,
                            out joined,
                            out totalCenterlines,
                            out failures,
                            out recognizeDetails,
                            out doorSummary,
                            out windowSummary);

                        HashSet<string> selectedLayers = new HashSet<string>(
                            mapRows.Where(x => !string.IsNullOrWhiteSpace(x.RawLayerName)).Select(x => x.RawLayerName),
                            StringComparer.OrdinalIgnoreCase);
                        WallRecognitionResult summarize = MergeResults(recognizeDetails);
                        string diagPath = DiagnosticRecorder.Write(
                            unitContext,
                            candidates,
                            selectedLayers,
                            summarize,
                            created,
                            failures);
                        string verticalLogPath = VerticalDimensionLogService.Write(verticalSettings, doorSummary, windowSummary);

                        TaskDialog.Show(
                            "M9-3",
                            "Map Rows: " + mapRows.Count + "\n" +
                            "Centerlines: " + totalCenterlines + "\n" +
                            "Merged: " + summarize.MergedWalls + "\n" +
                            "Refined: " + summarize.RefinedWalls + "\n" +
                            "Endpoint Clustered: " + summarize.ClusteredEndpointCount + "\n" +
                            "Endpoint Extended: " + summarize.ExtendedEndpointCount + "\n" +
                            "Duplicate Removed: " + summarize.DuplicateRemovedCount + "\n" +
                            "Collinear Merged: " + summarize.CollinearMergedCount + "\n" +
                            "Off-axis Snapped: " + summarize.OffAxisSnappedCount + "\n" +
                            "Created Elements: " + created + "\n" +
                            "Joined Pairs: " + joined + "\n" +
                            "Failures: " + failures.Count + "\n" +
                            "Diagnostic: " + diagPath + "\n" +
                            "VerticalStats: " + verticalLogPath);
                        return Result.Succeeded;
                    }
                }
            }
        }

        /// <summary>
        /// 按映射行批量创建墙、柱、门、窗，并执行可选 Join。
        /// </summary>
        private static void CreateElementsByMapRows(
            Document doc,
            CadDataset scaled,
            List<MapRow> mapRows,
            List<WallType> wallTypes,
            List<Level> levels,
            ElementId levelId,
            ElementId dwgId,
            bool joinWallsAfterCreate,
            VerticalDimensionSettings verticalSettings,
            out int createdCount,
            out int joinedCount,
            out int totalCenterlines,
            out List<string> failureMessages,
            out List<WallRecognitionResult> recognizeDetails,
            out DoorCreateResult doorSummary,
            out WindowCreateResult windowSummary)
        {
            createdCount = 0;
            joinedCount = 0;
            totalCenterlines = 0;
            failureMessages = new List<string>();
            recognizeDetails = new List<WallRecognitionResult>();
            doorSummary = new DoorCreateResult();
            windowSummary = new WindowCreateResult();
            mapRows = DeduplicateMapRows(mapRows);
            if (scaled == null || mapRows == null || mapRows.Count == 0)
            {
                return;
            }

            Level level = doc.GetElement(levelId) as Level;
            if (level == null)
            {
                failureMessages.Add("Target level is invalid.");
                return;
            }

            Dictionary<string, WallType> typeByName = wallTypes
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Name))
                .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, FamilySymbol> columnSymbolByName = new FilteredElementCollector(doc)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .Where(x => x.Category != null && x.Category.Id.IntegerValue == (int)BuiltInCategory.OST_StructuralColumns)
                .GroupBy(x => x.FamilyName + " : " + x.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, FamilySymbol> doorSymbolByName = new FilteredElementCollector(doc)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .Where(x => x.Category != null && x.Category.Id.IntegerValue == (int)BuiltInCategory.OST_Doors)
                .GroupBy(x => x.FamilyName + " : " + x.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, FamilySymbol> windowSymbolByName = new FilteredElementCollector(doc)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .Where(x => x.Category != null && x.Category.Id.IntegerValue == (int)BuiltInCategory.OST_Windows)
                .GroupBy(x => x.FamilyName + " : " + x.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, ElementId> levelIdByName = levels
                .Where(x => x != null && x.Id != null && !string.IsNullOrWhiteSpace(x.Name))
                .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

            List<Wall> createdWalls = new List<Wall>();
            using (TransactionGroup tg = new TransactionGroup(doc, "Create+Join Walls (M9-3)"))
            {
                tg.Start();
                using (Transaction tx = new Transaction(doc, "Create Walls (M9-3)"))
                {
                    tx.Start();
                    foreach (MapRow mapRow in mapRows)
                    {
                        if (mapRow == null ||
                            string.IsNullOrWhiteSpace(mapRow.RawLayerName))
                        {
                            continue;
                        }

                        string idempotencyKey = WizardIdempotencyStoreService.BuildRowKey(
                            mapRow.RawLayerName,
                            mapRow.Category,
                            levelId,
                            dwgId);
                        if (WizardIdempotencyStoreService.Contains(doc, idempotencyKey))
                        {
                            if (failureMessages.Count < 50)
                            {
                                failureMessages.Add("Skipped duplicate row: " + mapRow.RawLayerName + " [" + mapRow.Category + "]");
                            }

                            continue;
                        }

                        int rowCreatedBefore = createdCount;

                        if (mapRow.Category == MapCategory.Walls)
                        {
                            List<CadSegment> filteredSegments = scaled.Segments
                                .Where(s => s != null &&
                                            !string.IsNullOrWhiteSpace(s.RawLayerName) &&
                                            string.Equals(s.RawLayerName, mapRow.RawLayerName, StringComparison.OrdinalIgnoreCase))
                                .ToList();
                            List<string> layerStats = filteredSegments
                                .GroupBy(s => s.RawLayerName)
                                .Select(g => g.Key + ":" + g.Count())
                                .OrderByDescending(x => x)
                                .ToList();
                            DiagnosticRecorder.AppendDebug(
                                "[CreatePhase] RowLayer=" + mapRow.RawLayerName +
                                ", FilteredSegmentsLayerStats=" + string.Join(", ", layerStats));

                            HashSet<string> layerOnly = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                            {
                                mapRow.RawLayerName
                            };
                            double? expectedWidthMm = mapRow.ExpectedWidthMm.HasValue && mapRow.ExpectedWidthMm.Value > 0
                                ? mapRow.ExpectedWidthMm
                                : (double?)null;
                            WallRecognitionResult recognize = WallRecognitionEngine.RecognizeWalls(scaled.Segments, layerOnly, mapRow.Settings, expectedWidthMm);
                            recognizeDetails.Add(recognize);
                            totalCenterlines += recognize.Centerlines.Count;

                            WallType chosenType = ResolveWallType(typeByName, mapRow.RevitTypeName);
                            if (chosenType == null)
                            {
                                failureMessages.Add("No wall type for row layer: " + mapRow.RawLayerName);
                                continue;
                            }

                            int startCount = createdWalls.Count;
                            CreateWallsFromCenterlines(
                                doc,
                                recognize.Centerlines,
                                chosenType.Id,
                                level.Id,
                                mapRow.RawLayerName,
                                createdWalls,
                                mapRow.Settings,
                                ref createdCount,
                                failureMessages);

                            if (mapRow.Settings != null && mapRow.Settings.ParameterMappings != null && mapRow.Settings.ParameterMappings.Count > 0)
                            {
                                ApplyParameterMappings(
                                    createdWalls.Skip(startCount).Cast<Element>().ToList(),
                                    mapRow.Settings.ParameterMappings,
                                    levelIdByName,
                                    failureMessages);
                            }
                        }
                        else if (mapRow.Category == MapCategory.Columns)
                        {
                            FamilySymbol columnSymbol;
                            if (!columnSymbolByName.TryGetValue(mapRow.RevitTypeName ?? string.Empty, out columnSymbol))
                            {
                                failureMessages.Add("No column type for row layer: " + mapRow.RawLayerName);
                                continue;
                            }

                            List<ColumnCandidate> candidates = ColumnCandidateDetector.DetectByRawLayer(scaled.Segments, mapRow.RawLayerName);
                            List<FamilyInstance> placed = ColumnPlacementService.PlaceColumns(doc, candidates, columnSymbol, level);
                            createdCount += placed.Count;

                            if (mapRow.Settings != null && mapRow.Settings.ParameterMappings != null && mapRow.Settings.ParameterMappings.Count > 0)
                            {
                                ApplyParameterMappings(
                                    placed.Cast<Element>().ToList(),
                                    mapRow.Settings.ParameterMappings,
                                    levelIdByName,
                                    failureMessages);
                            }
                        }
                        else if (mapRow.Category == MapCategory.Doors)
                        {
                            List<Wall> hostWalls = GetHostWallsForDoor(doc, createdWalls);
                            DoorDetectResult detect = DoorCandidateDetector.DetectByRawLayerFromSegments(
                                scaled.Segments,
                                new DoorDetectSettings(),
                                mapRow.RawLayerName,
                                hostWalls);
                            DiagnosticRecorder.AppendDebug(
                                "[DoorStats] Layer=" + mapRow.RawLayerName +
                                ", DoorSegments=" + detect.DoorSegmentsTotal +
                                ", ArcSegments=" + detect.ArcSegmentsTotal +
                                ", RuleR3=" + detect.Rule3Count +
                                ", RuleR1=" + detect.Rule1Count +
                                ", RuleR2=" + detect.Rule2Count +
                                ", Candidates=" + (detect.Candidates == null ? 0 : detect.Candidates.Count));
                            double? expectedDoorWidthMm = ResolveDoorExpectedWidthMm(mapRow);
                            if (expectedDoorWidthMm.HasValue && expectedDoorWidthMm.Value > 0)
                            {
                                foreach (DoorCandidate candidate in detect.Candidates ?? new List<DoorCandidate>())
                                {
                                    if (candidate != null)
                                    {
                                        candidate.WidthMm = expectedDoorWidthMm.Value;
                                        candidate.WidthSource = "Expected";
                                    }
                                }
                            }

                            DoorCandidateLogWriter.Write(detect);
                            FamilySymbol doorSymbol = ResolveDoorSymbol(doorSymbolByName, mapRow.RevitTypeName);
                            if (doorSymbol == null)
                            {
                                failureMessages.Add("No door type for row layer: " + mapRow.RawLayerName);
                                continue;
                            }

                            VerticalDimensionSettings rowVertical = BuildVerticalByMapRow(mapRow, verticalSettings);
                            DoorCreateResult doorCreate = DoorCreatorService.CreateDoors(doc, detect.Candidates, doorSymbol, hostWalls, false, rowVertical);
                            doorSummary.CreatedDoors += doorCreate.CreatedDoors;
                            doorSummary.SkippedDoors += doorCreate.SkippedDoors;
                            doorSummary.DoorCandidates += doorCreate.DoorCandidates;
                            doorSummary.HeightSetSuccessCount += doorCreate.HeightSetSuccessCount;
                            doorSummary.HeightSetFailedCount += doorCreate.HeightSetFailedCount;
                            DiagnosticRecorder.AppendDebug(
                                "[DoorCreateStats] Layer=" + mapRow.RawLayerName +
                                ", Created=" + doorCreate.CreatedDoors +
                                ", Skipped=" + doorCreate.SkippedDoors +
                                ", HeightOk=" + doorCreate.HeightSetSuccessCount +
                                ", HeightFail=" + doorCreate.HeightSetFailedCount);
                            createdCount += doorCreate.CreatedDoors;
                            foreach (string reason in doorCreate.SkipReasons)
                            {
                                if (failureMessages.Count < 30)
                                {
                                    failureMessages.Add("Door: " + reason);
                                }
                            }
                        }
                        else if (mapRow.Category == MapCategory.Windows)
                        {
                            FamilySymbol windowSymbol = ResolveWindowSymbol(windowSymbolByName, mapRow.RevitTypeName);
                            if (windowSymbol == null)
                            {
                                failureMessages.Add("No window type for row layer: " + mapRow.RawLayerName);
                                continue;
                            }

                            WindowCreateSettings windowSettings = new WindowCreateSettings
                            {
                                DefaultSillHeightMm = verticalSettings?.WindowSillHeightMm ?? 900.0
                            };
                            List<WindowCandidate> windowCandidates = WindowCandidateBuilder.BuildByRawLayer(scaled.Segments, mapRow.RawLayerName, windowSettings);
                            List<Wall> hostWalls = GetHostWallsForDoor(doc, createdWalls);
                            WindowCreateResult windowCreate = WindowCreatorService.Create(
                                doc,
                                windowCandidates,
                                windowSettings,
                                BuildVerticalByMapRow(mapRow, verticalSettings),
                                windowSymbol,
                                hostWalls,
                                false);
                            windowSummary.CreatedCount += windowCreate.CreatedCount;
                            windowSummary.SkippedCount += windowCreate.SkippedCount;
                            windowSummary.TotalCandidates += windowCreate.TotalCandidates;
                            windowSummary.HeightSetSuccessCount += windowCreate.HeightSetSuccessCount;
                            windowSummary.HeightSetFailedCount += windowCreate.HeightSetFailedCount;
                            createdCount += windowCreate.CreatedCount;
                            DiagnosticRecorder.AppendDebug(
                                "[WindowCreateStats] Layer=" + mapRow.RawLayerName +
                                ", Created=" + windowCreate.CreatedCount +
                                ", Skipped=" + windowCreate.SkippedCount +
                                ", HeightOk=" + windowCreate.HeightSetSuccessCount +
                                ", HeightFail=" + windowCreate.HeightSetFailedCount);
                        }

                        if (createdCount > rowCreatedBefore)
                        {
                            WizardIdempotencyStoreService.MarkCreated(doc, idempotencyKey);
                        }
                    }

                    tx.Commit();
                }

                if (joinWallsAfterCreate)
                {
                    using (Transaction txJoin = new Transaction(doc, "Join Walls (M9-3)"))
                    {
                        txJoin.Start();
                        joinedCount = WallJoinService.JoinNearbyWalls(doc, createdWalls);
                        txJoin.Commit();
                    }
                }

                tg.Assimilate();
            }
        }

        /// <summary>
        /// 根据中心线候选创建墙元素，并写入高度/底偏移等参数。
        /// </summary>
        private static void CreateWallsFromCenterlines(
            Document doc,
            List<WallCenterlineCandidate> centerlines,
            ElementId wallTypeId,
            ElementId levelId,
            string expectedRawLayerName,
            List<Wall> createdWalls,
            AdvancedSettingsRow rowSettings,
            ref int createdCount,
            List<string> failureMessages)
        {
            if (centerlines == null || centerlines.Count == 0)
            {
                return;
            }

            double wallHeightMm = rowSettings != null && rowSettings.WallHeightMm.HasValue && rowSettings.WallHeightMm.Value > 0
                ? rowSettings.WallHeightMm.Value
                : DefaultWallHeightMm;
            double baseOffsetMm = rowSettings != null && rowSettings.WallBaseOffsetMm.HasValue
                ? rowSettings.WallBaseOffsetMm.Value
                : 0.0;
            double heightFt = UnitUtils.ConvertToInternalUnits(wallHeightMm, UnitTypeId.Millimeters);
            double baseOffsetFt = UnitUtils.ConvertToInternalUnits(baseOffsetMm, UnitTypeId.Millimeters);
            foreach (WallCenterlineCandidate c in centerlines)
            {
                try
                {
                    if (c == null || c.CenterLine == null || c.CenterLine.Length <= 1e-6)
                    {
                        failureMessages.Add("Invalid centerline.");
                        continue;
                    }

                    Wall wall = Wall.Create(doc, c.CenterLine, wallTypeId, levelId, heightFt, baseOffsetFt, false, false);
                    createdCount++;
                    createdWalls.Add(wall);
                    XYZ p0 = c.CenterLine.GetEndPoint(0);
                    XYZ p1 = c.CenterLine.GetEndPoint(1);
                    XYZ mid = new XYZ((p0.X + p1.X) * 0.5, (p0.Y + p1.Y) * 0.5, (p0.Z + p1.Z) * 0.5);
                    string sourceLayer = ResolveSourceRawLayer(c, expectedRawLayerName);
                    DiagnosticRecorder.AppendDebug(
                        "[WallCreated] Id=" + wall.Id.IntegerValue +
                        ", Mid=(" + mid.X.ToString("F4") + "," + mid.Y.ToString("F4") + "," + mid.Z.ToString("F4") + ")" +
                        ", SourceRawLayer=" + sourceLayer +
                        ", ThicknessMm=" + c.ThicknessMm.ToString("F2"));
                }
                catch (Exception ex)
                {
                    if (failureMessages.Count < 20)
                    {
                        failureMessages.Add(ex.Message);
                    }
                }
            }
        }

        /// <summary>
        /// 解析墙候选的来源图层名（用于日志定位）。
        /// </summary>
        private static string ResolveSourceRawLayer(WallCenterlineCandidate candidate, string fallbackLayer)
        {
            if (candidate != null)
            {
                if (candidate.SideA != null && !string.IsNullOrWhiteSpace(candidate.SideA.RawLayerName))
                {
                    return candidate.SideA.RawLayerName;
                }

                if (candidate.SideB != null && !string.IsNullOrWhiteSpace(candidate.SideB.RawLayerName))
                {
                    return candidate.SideB.RawLayerName;
                }
            }

            return string.IsNullOrWhiteSpace(fallbackLayer) ? "(unknown)" : fallbackLayer;
        }

        /// <summary>
        /// 将参数映射批量应用到创建元素上。
        /// </summary>
        private static void ApplyParameterMappings(
            List<Element> elements,
            List<ParameterMapping> mappings,
            Dictionary<string, ElementId> levelIdByName,
            List<string> failureMessages)
        {
            if (elements == null || mappings == null || mappings.Count == 0)
            {
                return;
            }

            for (int i = 0; i < elements.Count; i++)
            {
                Element element = elements[i];
                if (element == null)
                {
                    continue;
                }

                foreach (ParameterMapping mapping in mappings)
                {
                    if (mapping == null || string.IsNullOrWhiteSpace(mapping.ParameterName))
                    {
                        continue;
                    }

                    try
                    {
                        Parameter parameter = element.LookupParameter(mapping.ParameterName);
                        if (parameter == null || parameter.IsReadOnly)
                        {
                            continue;
                        }

                        SetParameterValue(parameter, mapping, levelIdByName);
                    }
                    catch (Exception ex)
                    {
                        if (failureMessages.Count < 30)
                        {
                            failureMessages.Add("Parameter mapping failed: " + mapping.ParameterName + " - " + ex.Message);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 按参数存储类型写入映射值。
        /// </summary>
        private static void SetParameterValue(
            Parameter parameter,
            ParameterMapping mapping,
            Dictionary<string, ElementId> levelIdByName)
        {
            string textValue = mapping.Value == null ? string.Empty : mapping.Value.ToString();
            switch (parameter.StorageType)
            {
                case StorageType.String:
                    parameter.Set(textValue ?? string.Empty);
                    break;
                case StorageType.Integer:
                    int intValue;
                    if (bool.TryParse(textValue, out bool boolValue))
                    {
                        parameter.Set(boolValue ? 1 : 0);
                        return;
                    }

                    if (int.TryParse(textValue, out intValue))
                    {
                        parameter.Set(intValue);
                    }
                    break;
                case StorageType.Double:
                    double doubleValue;
                    if (double.TryParse(textValue, out doubleValue))
                    {
                        parameter.Set(doubleValue);
                    }
                    break;
                case StorageType.ElementId:
                    if (!string.IsNullOrWhiteSpace(textValue))
                    {
                        ElementId id;
                        if (levelIdByName != null && levelIdByName.TryGetValue(textValue, out id))
                        {
                            parameter.Set(id);
                            return;
                        }

                        int idInt;
                        if (int.TryParse(textValue, out idInt))
                        {
                            parameter.Set(new ElementId(idInt));
                        }
                    }
                    break;
                default:
                    break;
            }
        }

        /// <summary>
        /// 解析墙类型；未命中时回退到首个可用类型。
        /// </summary>
        private static WallType ResolveWallType(Dictionary<string, WallType> typeByName, string typeName)
        {
            if (!string.IsNullOrWhiteSpace(typeName))
            {
                WallType mapped;
                if (typeByName.TryGetValue(typeName, out mapped))
                {
                    return mapped;
                }
            }

            return typeByName.Count > 0 ? typeByName.Values.First() : null;
        }

        /// <summary>
        /// 根据名称解析门族符号。
        /// </summary>
        private static FamilySymbol ResolveDoorSymbol(Dictionary<string, FamilySymbol> symbolByName, string typeName)
        {
            if (!string.IsNullOrWhiteSpace(typeName))
            {
                FamilySymbol mapped;
                if (symbolByName.TryGetValue(typeName, out mapped))
                {
                    return mapped;
                }
            }

            return symbolByName.Count > 0 ? symbolByName.Values.First() : null;
        }

        /// <summary>
        /// 根据名称解析窗族符号。
        /// </summary>
        private static FamilySymbol ResolveWindowSymbol(Dictionary<string, FamilySymbol> symbolByName, string typeName)
        {
            if (!string.IsNullOrWhiteSpace(typeName))
            {
                FamilySymbol mapped;
                if (symbolByName.TryGetValue(typeName, out mapped))
                {
                    return mapped;
                }
            }

            return symbolByName.Count > 0 ? symbolByName.Values.First() : null;
        }

        /// <summary>
        /// 构建当前映射行的垂直参数（图层设置优先，全局设置兜底）。
        /// </summary>
        private static VerticalDimensionSettings BuildVerticalByMapRow(MapRow mapRow, VerticalDimensionSettings fallback)
        {
            VerticalDimensionSettings global = fallback ?? new VerticalDimensionSettings();
            AdvancedSettingsRow s = mapRow != null ? mapRow.Settings : null;
            return new VerticalDimensionSettings
            {
                WallHeightMm = s != null && s.WallHeightMm.HasValue && s.WallHeightMm.Value > 0 ? s.WallHeightMm.Value : global.WallHeightMm,
                WallBaseOffsetMm = s != null && s.WallBaseOffsetMm.HasValue ? s.WallBaseOffsetMm.Value : global.WallBaseOffsetMm,
                DoorHeightMm = s != null && s.DoorHeightMm.HasValue && s.DoorHeightMm.Value > 0 ? s.DoorHeightMm.Value : global.DoorHeightMm,
                DoorHeadHeightMm = s != null && s.DoorHeightMm.HasValue && s.DoorHeightMm.Value > 0 ? s.DoorHeightMm.Value : global.DoorHeadHeightMm,
                PreferHeadHeightForDoor = s != null && s.DoorPreferHeadHeight.HasValue ? s.DoorPreferHeadHeight.Value : global.PreferHeadHeightForDoor,
                WindowHeightMm = s != null && s.WindowHeightMm.HasValue && s.WindowHeightMm.Value > 0 ? s.WindowHeightMm.Value : global.WindowHeightMm,
                WindowSillHeightMm = s != null && s.WindowSillHeightMm.HasValue && s.WindowSillHeightMm.Value >= 0 ? s.WindowSillHeightMm.Value : global.WindowSillHeightMm,
                WindowHeadHeightMm = global.WindowHeadHeightMm,
                PreferSillPlusHeight = s != null && s.WindowUseSillPlusHeight.HasValue ? s.WindowUseSillPlusHeight.Value : global.PreferSillPlusHeight
            };
        }

        /// <summary>
        /// 获取门创建所需宿主墙集合。
        /// </summary>
        private static List<Wall> GetHostWallsForDoor(Document doc, List<Wall> createdWalls)
        {
            List<Wall> all = new FilteredElementCollector(doc)
                .OfClass(typeof(Wall))
                .Cast<Wall>()
                .ToList();

            foreach (Wall wall in createdWalls ?? new List<Wall>())
            {
                if (wall == null)
                {
                    continue;
                }

                if (!all.Any(x => x != null && x.Id.IntegerValue == wall.Id.IntegerValue))
                {
                    all.Add(wall);
                }
            }

            return all;
        }

        /// <summary>
        /// 对映射行按“图层+类别”去重。
        /// </summary>
        private static List<MapRow> DeduplicateMapRows(IEnumerable<MapRow> source)
        {
            List<MapRow> result = new List<MapRow>();
            if (source == null)
            {
                return result;
            }

            HashSet<string> keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (MapRow row in source)
            {
                if (row == null || string.IsNullOrWhiteSpace(row.RawLayerName))
                {
                    continue;
                }

                string key = row.RawLayerName.Trim() + "|" + row.Category.ToString();
                if (keys.Add(key))
                {
                    result.Add(row);
                }
            }

            return result;
        }

        /// <summary>
        /// 构建分析上下文：CAD 线段、单位缩放和候选图层评分。
        /// </summary>
        private static void BuildAnalyzeContext(
            Document doc,
            ImportInstance importInstance,
            SourceUnit selectedUnit,
            out UnitContext unitContext,
            out CadDataset scaled,
            out List<WallLayerCandidate> candidates)
        {
            CadSegmentBuildResult buildResult = CadSegmentBuilder.BuildSegments(doc, importInstance, null);
            CadDataset original = CadDatasetBuilder.Build(buildResult);
            unitContext = UnitScaleResolver.Resolve(selectedUnit);
            scaled = CadDatasetScaler.Scale(original, unitContext);
            candidates = WallLayerScoringService.Score(scaled);
        }

        /// <summary>
        /// 组合并排序图层候选列表。
        /// </summary>
        private static List<string> BuildLayerOptions(List<WallLayerCandidate> candidates, CadDataset scaled)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (WallLayerCandidate c in candidates ?? new List<WallLayerCandidate>())
            {
                if (!string.IsNullOrWhiteSpace(c.RawLayerName))
                {
                    set.Add(c.RawLayerName);
                }
            }

            if (scaled != null)
            {
                foreach (CadSegment s in scaled.Segments)
                {
                    if (s != null && !string.IsNullOrWhiteSpace(s.RawLayerName))
                    {
                        set.Add(s.RawLayerName);
                    }
                }
            }

            return set.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>
        /// 解析门期望宽度（优先设置值，回退映射值）。
        /// </summary>
        private static double? ResolveDoorExpectedWidthMm(MapRow mapRow)
        {
            if (mapRow == null)
            {
                return null;
            }

            if (mapRow.Settings != null && mapRow.Settings.DoorExpectedWidthMm.HasValue && mapRow.Settings.DoorExpectedWidthMm.Value > 0)
            {
                return mapRow.Settings.DoorExpectedWidthMm.Value;
            }

            if (mapRow.ExpectedWidthMm.HasValue && mapRow.ExpectedWidthMm.Value > 0)
            {
                return mapRow.ExpectedWidthMm.Value;
            }

            return null;
        }

        /// <summary>
        /// 合并多行墙识别统计结果。
        /// </summary>
        private static WallRecognitionResult MergeResults(List<WallRecognitionResult> details)
        {
            WallRecognitionResult result = new WallRecognitionResult();
            foreach (WallRecognitionResult item in details ?? new List<WallRecognitionResult>())
            {
                if (item == null)
                {
                    continue;
                }

                result.TotalWallSegments += item.TotalWallSegments;
                result.TypeADoubleLineWalls += item.TypeADoubleLineWalls;
                result.TypeBSingleLineWalls += item.TypeBSingleLineWalls;
                result.MergedWalls += item.MergedWalls;
                result.RefinedWalls += item.RefinedWalls;
                result.ClusteredEndpointCount += item.ClusteredEndpointCount;
                result.ExtendedEndpointCount += item.ExtendedEndpointCount;
                result.DuplicateRemovedCount += item.DuplicateRemovedCount;
                result.CollinearMergedCount += item.CollinearMergedCount;
                result.OffAxisSnappedCount += item.OffAxisSnappedCount;
                if (item.Centerlines != null)
                {
                    result.Centerlines.AddRange(item.Centerlines);
                }
            }

            return result;
        }

        /// <summary>
        /// 获取当前文档所有 CAD 导入实例。
        /// </summary>
        private static List<ImportInstance> GetAllImportInstances(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(ImportInstance))
                .Cast<ImportInstance>()
                .ToList();
        }

        /// <summary>
        /// 获取当前文档楼层列表（按标高排序）。
        /// </summary>
        private static List<Level> GetAllLevels(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(x => x.Elevation)
                .ToList();
        }

        /// <summary>
        /// 获取基础墙类型列表。
        /// </summary>
        private static List<WallType> GetBasicWallTypes(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(WallType))
                .Cast<WallType>()
                .Where(x => x.Kind == WallKind.Basic)
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// 获取指定类别族类型名称列表。
        /// </summary>
        private static List<string> GetFamilySymbolTypeNames(Document doc, BuiltInCategory category)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .Where(x => x.Category != null && x.Category.Id.IntegerValue == (int)category)
                .Select(x => x.FamilyName + " : " + x.Name)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// 构建墙参数可映射选项集合。
        /// </summary>
        private static List<ParameterOption> BuildWallParameterOptions(Document doc, List<WallType> wallTypes)
        {
            Dictionary<string, ParameterOption> dict = new Dictionary<string, ParameterOption>(StringComparer.OrdinalIgnoreCase);

            Wall sampleWall = new FilteredElementCollector(doc)
                .OfClass(typeof(Wall))
                .Cast<Wall>()
                .FirstOrDefault();
            if (sampleWall != null)
            {
                AddWritableParameters(dict, sampleWall.Parameters);
            }

            foreach (WallType wallType in wallTypes ?? new List<WallType>())
            {
                if (wallType == null)
                {
                    continue;
                }

                AddWritableParameters(dict, wallType.Parameters);
            }

            EnsureFallback(dict, "Top Constraint", StorageType.ElementId, true);
            EnsureFallback(dict, "Base Constraint", StorageType.ElementId, true);
            EnsureFallback(dict, "Comments", StorageType.String, false);
            EnsureFallback(dict, "Mark", StorageType.String, false);

            return dict.Values
                .OrderBy(x => x.ParameterName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// 收集可写参数并加入参数选项字典。
        /// </summary>
        private static void AddWritableParameters(
            Dictionary<string, ParameterOption> dict,
            ParameterSet parameters)
        {
            if (parameters == null)
            {
                return;
            }

            foreach (Parameter parameter in parameters)
            {
                if (parameter == null || parameter.IsReadOnly || parameter.Definition == null)
                {
                    continue;
                }

                string name = parameter.Definition.Name;
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                if (dict.ContainsKey(name))
                {
                    continue;
                }

                bool isLevelElementId = parameter.StorageType == StorageType.ElementId &&
                                        (name.IndexOf("Level", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         name.IndexOf("Constraint", StringComparison.OrdinalIgnoreCase) >= 0);
                dict[name] = new ParameterOption
                {
                    ParameterName = name,
                    StorageType = parameter.StorageType.ToString(),
                    IsLevelElementId = isLevelElementId
                };
            }
        }

        /// <summary>
        /// 为常用参数补充兜底选项。
        /// </summary>
        private static void EnsureFallback(
            Dictionary<string, ParameterOption> dict,
            string name,
            StorageType storageType,
            bool isLevelElementId)
        {
            if (dict.ContainsKey(name))
            {
                return;
            }

            dict[name] = new ParameterOption
            {
                ParameterName = name,
                StorageType = storageType.ToString(),
                IsLevelElementId = isLevelElementId
            };
        }

        /// <summary>
        /// 解析默认楼层（活动视图优先，首层兜底）。
        /// </summary>
        private static ElementId ResolveDefaultLevelId(Document doc, List<Level> levels)
        {
            View activeView = doc.ActiveView;
            if (activeView != null && activeView.GenLevel != null)
            {
                return activeView.GenLevel.Id;
            }

            Level level = levels.FirstOrDefault();
            return level != null ? level.Id : ElementId.InvalidElementId;
        }

        /// <summary>
        /// 从当前选择集中获取 CAD 导入实例。
        /// </summary>
        private static ImportInstance GetSelectedImportInstance(UIDocument uiDoc)
        {
            ICollection<ElementId> selectedIds = uiDoc.Selection.GetElementIds();
            foreach (ElementId id in selectedIds)
            {
                ImportInstance x = uiDoc.Document.GetElement(id) as ImportInstance;
                if (x != null)
                {
                    return x;
                }
            }

            return null;
        }

    }
}

