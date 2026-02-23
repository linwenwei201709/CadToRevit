using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using CadToRevit.Models;
using CadToRevit.Models.Mapping;
using CadToRevit.Services.Config;
using CadToRevit.Services.Diagnostics;
using CadToRevit.Services.Topology;

namespace CadToRevit.Services
{
    /// <summary>
    /// 墙识别核心入口：
    /// 1) 按图层筛选线段
    /// 2) 双线/单线识别中心线
    /// 3) 拓扑修复与合并
    /// 4) 输出可创建墙的中心线结果
    /// </summary>
    public static class WallRecognitionEngine
    {
        /// <summary>
        /// 墙识别入口（按图层），不指定图层高级参数。
        /// </summary>
        public static WallRecognitionResult RecognizeWalls(
            List<CadSegment> segments,
            ISet<string> selectedRawLayers)
        {
            return RecognizeWalls(segments, selectedRawLayers, null);
        }

        /// <summary>
        /// 墙识别入口（按图层），可传入图层高级参数。
        /// </summary>
        public static WallRecognitionResult RecognizeWalls(
            List<CadSegment> segments,
            ISet<string> selectedRawLayers,
            AdvancedSettingsRow rowSettings)
        {
            return RecognizeWalls(segments, selectedRawLayers, rowSettings, null);
        }

        /// <summary>
        /// 墙识别入口（按图层），可传入图层高级参数与期望墙厚。
        /// 该重载是图层模式的完整入口，其他同名重载最终都会汇总到这里。
        /// </summary>
        public static WallRecognitionResult RecognizeWalls(
            List<CadSegment> segments,
            ISet<string> selectedRawLayers,
            AdvancedSettingsRow rowSettings,
            double? expectedWidthMm)
        {
            // 指定图层为空时，退回到语义层（SemanticLayer=WALL）模式。
            if (selectedRawLayers == null || selectedRawLayers.Count == 0)
            {
                return RecognizeWalls(segments);
            }

            List<CadSegment> filtered = segments == null
                ? new List<CadSegment>()
                : segments.Where(s => s != null &&
                                      !s.IsArc &&
                                      !string.IsNullOrWhiteSpace(s.RawLayerName) &&
                                      selectedRawLayers.Contains(s.RawLayerName))
                          .ToList();

            List<string> rawLayerCounts = filtered
                .GroupBy(s => s.RawLayerName)
                .Select(g => new { Name = g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count)
                .Select(x => x.Name + ":" + x.Count)
                .ToList();
            DiagnosticRecorder.AppendDebug(
                "[WallRecognize] SelectedLayers=" + string.Join(",", selectedRawLayers) +
                ", SegmentCount=" + filtered.Count +
                ", RawLayerNameCounts=" + string.Join(", ", rawLayerCounts));

            // 进入统一识别流程（双线 + 单线 + 拓扑修复）。
            return RecognizeFromWallSegments(filtered, rowSettings, expectedWidthMm, selectedRawLayers);
        }

        /// <summary>
        /// 墙识别入口（语义层模式）：
        /// 当未指定图层时，仅识别 SemanticLayer = WALL 的线段。
        /// </summary>
        public static WallRecognitionResult RecognizeWalls(List<CadSegment> segments)
        {
            WallRecognitionResult result = new WallRecognitionResult();
            if (segments == null)
            {
                return result;
            }

            List<CadSegment> wallSegments = segments
                .Where(x => !x.IsArc)
                .Where(x => string.Equals(x.SemanticLayer, "WALL", StringComparison.OrdinalIgnoreCase))
                .Where(IsValidLineSegment)
                .ToList();
            return RecognizeFromWallSegments(wallSegments, null, null, null);
        }

        /// <summary>
        /// 对输入墙线段执行完整识别流程，返回可创建墙中心线及统计信息。
        /// </summary>
        private static WallRecognitionResult RecognizeFromWallSegments(
            List<CadSegment> wallSegments,
            AdvancedSettingsRow rowSettings,
            double? expectedWidthMm,
            ISet<string> selectedRawLayers)
        {
            WallRecognitionResult result = new WallRecognitionResult();
            WallRecognitionConfig cfg = WallRecognitionConfigProvider.Load();
            WallRecognitionConfigDerived cfgFt = WallRecognitionConfigProvider.LoadDerived(selectedRawLayers);

            // 图层覆盖参数优先于全局识别参数。
            ApplyRowOverrides(cfgFt, rowSettings);
            ApplyJunctureOverrides(cfgFt, rowSettings != null ? rowSettings.Juncture : null);
            wallSegments = (wallSegments ?? new List<CadSegment>())
                .Where(IsValidLineSegment)
                .ToList();
            result.TotalWallSegments = wallSegments.Count;
            if (wallSegments.Count == 0)
            {
                return result;
            }

            double targetThicknessMm = expectedWidthMm.HasValue && expectedWidthMm.Value > 0
                ? expectedWidthMm.Value
                : cfg.DefaultSingleWallThicknessMm;

            WallDetectSettings s1 = new WallDetectSettings
            {
                TargetThicknessFt = MmToFt(targetThicknessMm),
                ThicknessTolFt = cfgFt.WallThicknessTolFt,
                ParallelAngleTolDeg = cfgFt.ParallelAngleTolDeg,
                MinOverlapFt = cfgFt.MinWallLengthFt * 0.2
            };
            WallDetectResult stage1 = WallCenterlineDetector.Detect(wallSegments, s1);
            result.TypeADoubleLineWalls = stage1.Centerlines.Count;

            HashSet<int> usedSegmentIds = new HashSet<int>();
            foreach (WallCenterlineCandidate c in stage1.Centerlines)
            {
                if (c.SideA != null)
                {
                    usedSegmentIds.Add(c.SideA.SegmentId);
                }

                if (c.SideB != null)
                {
                    usedSegmentIds.Add(c.SideB.SegmentId);
                }
            }

            List<WallCenterlineCandidate> stage2 = BuildSingleLineCandidates(
                wallSegments,
                usedSegmentIds,
                cfgFt.MinWallLengthFt,
                targetThicknessMm);
            int filteredByMinLength = wallSegments.Count(s =>
                s != null &&
                !usedSegmentIds.Contains(s.SegmentId) &&
                s.P0 != null &&
                s.P1 != null &&
                s.P0.DistanceTo(s.P1) < cfgFt.MinWallLengthFt);
            result.TypeBSingleLineWalls = stage2.Count;
            DiagnosticRecorder.AppendDebug(
                "[WallRecognize] Stage1DoubleLine=" + result.TypeADoubleLineWalls +
                ", Stage2SingleLine=" + result.TypeBSingleLineWalls +
                ", FilteredByMinLength=" + filteredByMinLength +
                ", TargetThicknessMm=" + targetThicknessMm.ToString("F2") +
                ", TolMm=" + cfg.WallThicknessTolMm.ToString("F2"));

            List<WallCenterlineCandidate> all = new List<WallCenterlineCandidate>();
            all.AddRange(stage1.Centerlines);
            all.AddRange(stage2);

            // 先做几何合并，再做拓扑修复（端点聚类、延伸、去重、吸附等）。
            List<WallCenterlineCandidate> merged = MergeCenterlines(all, cfgFt.EndpointMergeTolFt, cfgFt.ParallelAngleTolDeg, cfg.WallThicknessTolMm);
            WallTopologyRefineResult refined = WallTopologyRefiner.Refine(merged, cfgFt);
            result.MergedWalls = merged.Count;
            result.RefinedWalls = refined.Centerlines.Count;
            result.ClusteredEndpointCount = refined.ClusteredEndpointCount;
            result.ExtendedEndpointCount = refined.ExtendedEndpointCount;
            result.DuplicateRemovedCount = refined.DuplicateRemovedCount;
            result.OffAxisSnappedCount = refined.OffAxisSnappedCount;
            result.CollinearMergedCount = refined.CollinearMergedCount;
            result.Centerlines = refined.Centerlines;
            DiagnosticRecorder.AppendDebug(
                "[WallStats] Merged=" + result.MergedWalls +
                ", Refined=" + result.RefinedWalls +
                ", Clustered=" + result.ClusteredEndpointCount +
                ", ExtendedTotal=" + result.ExtendedEndpointCount +
                ", CollinearMerged=" + result.CollinearMergedCount +
                ", DuplicateRemoved=" + result.DuplicateRemovedCount);
            return result;
        }

        /// <summary>
        /// 应用连接修复参数（Juncture）到拓扑识别配置。
        /// </summary>
        private static void ApplyJunctureOverrides(
            WallRecognitionConfigDerived cfgFt,
            JunctureSettings juncture)
        {
            // 连接修复参数（Juncture）映射到拓扑配置。
            if (cfgFt == null || juncture == null)
            {
                return;
            }

            double ignoreSmall = MmToFt(juncture.IgnoreSmallerThanMm);
            double minWidth = MmToFt(juncture.MinJunctureWidthMm);
            double ignoreLarge = MmToFt(juncture.IgnoreLargerThanMm);
            double maxWidth = MmToFt(juncture.MaxJunctureWidthMm);

            if (ignoreSmall > 0)
            {
                cfgFt.TopologyIgnoreSmallerThanFt = ignoreSmall;
            }

            if (minWidth > 0)
            {
                cfgFt.TopologyMinJunctureWidthFt = minWidth;
                cfgFt.TopologyEndpointClusterTolFt = minWidth;
            }

            if (ignoreLarge > 0)
            {
                cfgFt.TopologyIgnoreLargerThanFt = ignoreLarge;
            }

            if (maxWidth > 0)
            {
                cfgFt.TopologyMaxJunctureWidthFt = maxWidth;
                cfgFt.TopologyExtendSearchTolFt = maxWidth;
            }
        }

        /// <summary>
        /// 应用图层级高级参数到识别配置（仅在启用图层覆盖时生效）。
        /// </summary>
        private static void ApplyRowOverrides(
            WallRecognitionConfigDerived cfgFt,
            AdvancedSettingsRow rowSettings)
        {
            // 仅当“启用图层覆盖”勾选时才应用图层级参数。
            if (cfgFt == null || rowSettings == null || !rowSettings.EnableLayerOverride)
            {
                return;
            }

            if (rowSettings.WallMinWallLengthMm.HasValue && rowSettings.WallMinWallLengthMm.Value > 0)
            {
                cfgFt.MinWallLengthFt = MmToFt(rowSettings.WallMinWallLengthMm.Value);
            }

            if (rowSettings.WallThicknessTolMm.HasValue && rowSettings.WallThicknessTolMm.Value > 0)
            {
                cfgFt.WallThicknessTolFt = MmToFt(rowSettings.WallThicknessTolMm.Value);
            }

            if (rowSettings.WallMaxWallThicknessMm.HasValue && rowSettings.WallMaxWallThicknessMm.Value > 0)
            {
                cfgFt.MaxWallThicknessFt = MmToFt(rowSettings.WallMaxWallThicknessMm.Value);
            }

            if (rowSettings.WallDefaultSingleWallThicknessMm.HasValue && rowSettings.WallDefaultSingleWallThicknessMm.Value > 0)
            {
                cfgFt.DefaultSingleWallThicknessFt = MmToFt(rowSettings.WallDefaultSingleWallThicknessMm.Value);
            }

            if (rowSettings.WallParallelAngleTolDeg.HasValue && rowSettings.WallParallelAngleTolDeg.Value > 0)
            {
                cfgFt.ParallelAngleTolDeg = rowSettings.WallParallelAngleTolDeg.Value;
            }

            if (rowSettings.WallEndpointMergeTolMm.HasValue && rowSettings.WallEndpointMergeTolMm.Value > 0)
            {
                cfgFt.EndpointMergeTolFt = MmToFt(rowSettings.WallEndpointMergeTolMm.Value);
            }

            if (rowSettings.WallArcThicknessTolMm.HasValue && rowSettings.WallArcThicknessTolMm.Value > 0)
            {
                cfgFt.ArcThicknessTolFt = MmToFt(rowSettings.WallArcThicknessTolMm.Value);
            }

            if (rowSettings.WallEndpointClusterTolMm.HasValue && rowSettings.WallEndpointClusterTolMm.Value > 0)
            {
                cfgFt.TopologyEndpointClusterTolFt = MmToFt(rowSettings.WallEndpointClusterTolMm.Value);
            }

            if (rowSettings.WallExtendSearchTolMm.HasValue && rowSettings.WallExtendSearchTolMm.Value > 0)
            {
                cfgFt.TopologyExtendSearchTolFt = MmToFt(rowSettings.WallExtendSearchTolMm.Value);
            }

            if (rowSettings.WallDuplicateTolMm.HasValue && rowSettings.WallDuplicateTolMm.Value > 0)
            {
                cfgFt.TopologyDuplicateTolFt = MmToFt(rowSettings.WallDuplicateTolMm.Value);
            }

            if (rowSettings.WallAngleSnapDeg.HasValue && rowSettings.WallAngleSnapDeg.Value > 0)
            {
                cfgFt.TopologyAngleSnapDeg = rowSettings.WallAngleSnapDeg.Value;
            }

            if (rowSettings.WallEnableOrthogonalSnap.HasValue)
            {
                cfgFt.EnableTopologyOrthogonalSnap = rowSettings.WallEnableOrthogonalSnap.Value;
            }

            if (rowSettings.WallEnableExtendToIntersection.HasValue)
            {
                cfgFt.EnableTopologyExtendToIntersection = rowSettings.WallEnableExtendToIntersection.Value;
            }

            if (rowSettings.WallEnableEndpointClustering.HasValue)
            {
                cfgFt.EnableTopologyEndpointClustering = rowSettings.WallEnableEndpointClustering.Value;
            }

            if (rowSettings.WallEnableDuplicateRemoval.HasValue)
            {
                cfgFt.EnableTopologyDuplicateRemoval = rowSettings.WallEnableDuplicateRemoval.Value;
            }

            if (rowSettings.WallEnableExtendCollinear.HasValue)
            {
                cfgFt.EnableTopologyExtendCollinear = rowSettings.WallEnableExtendCollinear.Value;
            }

            if (rowSettings.WallExtendCollinearTolMm.HasValue && rowSettings.WallExtendCollinearTolMm.Value > 0)
            {
                cfgFt.TopologyExtendCollinearTolFt = MmToFt(rowSettings.WallExtendCollinearTolMm.Value);
            }

            if (rowSettings.WallCollinearOffsetTolMm.HasValue && rowSettings.WallCollinearOffsetTolMm.Value > 0)
            {
                cfgFt.TopologyCollinearOffsetTolFt = MmToFt(rowSettings.WallCollinearOffsetTolMm.Value);
            }

            if (rowSettings.WallExtendProjectionTolMm.HasValue && rowSettings.WallExtendProjectionTolMm.Value > 0)
            {
                cfgFt.TopologyExtendProjectionTolFt = MmToFt(rowSettings.WallExtendProjectionTolMm.Value);
            }

            if (rowSettings.WallUseDirectionalClustering.HasValue)
            {
                cfgFt.TopologyUseDirectionalClustering = rowSettings.WallUseDirectionalClustering.Value;
            }
        }

        /// <summary>
        /// 毫米转换为英尺。
        /// </summary>
        private static double MmToFt(double mm)
        {
            // 毫米转英尺；非法值回退为 0。
            return mm > 0 ? mm / 304.8 : 0.0;
        }

        /// <summary>
        /// 判断是否为可参与识别的有效直线线段。
        /// </summary>
        private static bool IsValidLineSegment(CadSegment s)
        {
            // 仅保留非零长度的有效线段。
            if (s == null || s.P0 == null || s.P1 == null)
            {
                return false;
            }

            return s.P0.DistanceTo(s.P1) > 1e-6;
        }

        /// <summary>
        /// 基于未参与双线配对的线段构建单线墙候选。
        /// </summary>
        private static List<WallCenterlineCandidate> BuildSingleLineCandidates(
            List<CadSegment> wallSegments,
            HashSet<int> usedSegmentIds,
            double minWallLengthFt,
            double defaultThicknessMm)
        {
            // 将未参与双线配对的线段，按单线墙候选补齐。
            List<WallCenterlineCandidate> result = new List<WallCenterlineCandidate>();
            foreach (CadSegment s in wallSegments)
            {
                if (usedSegmentIds.Contains(s.SegmentId))
                {
                    continue;
                }

                double lenFt = s.P0.DistanceTo(s.P1);
                if (lenFt < minWallLengthFt)
                {
                    continue;
                }

                result.Add(new WallCenterlineCandidate
                {
                    CenterLine = Line.CreateBound(s.P0, s.P1),
                    ThicknessMm = defaultThicknessMm,
                    SideA = s,
                    SideB = null,
                    OverlapLengthMm = UnitUtils.ConvertFromInternalUnits(lenFt, UnitTypeId.Millimeters)
                });
            }

            return result;
        }

        /// <summary>
        /// 合并可连接的中心线，减少碎段并提升创建稳定性。
        /// </summary>
        private static List<WallCenterlineCandidate> MergeCenterlines(
            List<WallCenterlineCandidate> input,
            double endpointTolFeet,
            double parallelAngleTolDeg,
            double thicknessTolMm)
        {
            // 迭代合并：方向近似平行 + 共线 + 端点可接触 才允许合并。
            if (input == null || input.Count == 0)
            {
                return new List<WallCenterlineCandidate>();
            }

            double cosTol = Math.Cos(parallelAngleTolDeg * Math.PI / 180.0);

            List<WallCenterlineCandidate> work = input
                .Where(x => x.CenterLine != null && x.CenterLine.Length > 1e-6)
                .Select(x => new WallCenterlineCandidate
                {
                    CenterLine = x.CenterLine,
                    ThicknessMm = x.ThicknessMm,
                    SideA = x.SideA,
                    SideB = x.SideB,
                    OverlapLengthMm = x.OverlapLengthMm
                })
                .ToList();

            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = 0; i < work.Count; i++)
                {
                    for (int j = i + 1; j < work.Count; j++)
                    {
                        Line a = work[i].CenterLine;
                        Line b = work[j].CenterLine;
                        XYZ da = Normalize(a.Direction);
                        XYZ db = Normalize(b.Direction);
                        if (Math.Abs(Dot(da, db)) < cosTol)
                        {
                            continue;
                        }

                        if (!IsCollinear2D(a, b, endpointTolFeet))
                        {
                            continue;
                        }

                        if (!HasEndpointTouch(a, b, endpointTolFeet))
                        {
                            continue;
                        }

                        Line merged = MergeTwoLines2D(a, b);
                        if (merged == null)
                        {
                            continue;
                        }

                        work[i].CenterLine = merged;
                        work[i].ThicknessMm = MergeThickness(work[i].ThicknessMm, work[j].ThicknessMm, a.Length, b.Length, thicknessTolMm);
                        work[i].OverlapLengthMm += work[j].OverlapLengthMm;
                        work.RemoveAt(j);
                        changed = true;
                        goto NextRound;
                    }
                }

            NextRound:
                ;
            }

            return work;
        }

        /// <summary>
        /// 合并两条中心线时的厚度融合策略。
        /// </summary>
        private static double MergeThickness(double aMm, double bMm, double lenAFt, double lenBFt, double tolMm)
        {
            // 厚度接近取平均；差异较大时保留较长墙段的厚度。
            if (Math.Abs(aMm - bMm) <= tolMm)
            {
                return (aMm + bMm) * 0.5;
            }

            return lenAFt >= lenBFt ? aMm : bMm;
        }

        /// <summary>
        /// 判断两线端点是否在给定容差内接触。
        /// </summary>
        private static bool HasEndpointTouch(Line a, Line b, double tol)
        {
            // 端点距离在容差内，视为可连接。
            XYZ[] pa = { a.GetEndPoint(0), a.GetEndPoint(1) };
            XYZ[] pb = { b.GetEndPoint(0), b.GetEndPoint(1) };
            foreach (XYZ p in pa)
            {
                foreach (XYZ q in pb)
                {
                    if (p.DistanceTo(q) <= tol)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 判断两条线在二维平面内是否近似共线。
        /// </summary>
        private static bool IsCollinear2D(Line a, Line b, double tol)
        {
            // 基于 2D 法向距离判断两线是否近似共线。
            XYZ ap0 = a.GetEndPoint(0);
            XYZ ap1 = a.GetEndPoint(1);
            XYZ bp0 = b.GetEndPoint(0);
            XYZ da = Normalize(ap1 - ap0);
            XYZ n = new XYZ(-da.Y, da.X, 0);
            double dist = Math.Abs(Dot(bp0 - ap0, n));
            return dist <= tol;
        }

        /// <summary>
        /// 将两条共线且可连接的线段合并为一条新线段。
        /// </summary>
        private static Line MergeTwoLines2D(Line a, Line b)
        {
            // 按投影范围取最小/最大端，生成合并后的中心线。
            XYZ p0 = a.GetEndPoint(0);
            XYZ p1 = a.GetEndPoint(1);
            XYZ u = Normalize(p1 - p0);
            XYZ[] pts = { a.GetEndPoint(0), a.GetEndPoint(1), b.GetEndPoint(0), b.GetEndPoint(1) };
            double minS = double.MaxValue;
            double maxS = double.MinValue;
            foreach (XYZ p in pts)
            {
                double s = Dot(p, u);
                if (s < minS)
                {
                    minS = s;
                }

                if (s > maxS)
                {
                    maxS = s;
                }
            }

            XYZ c0 = PointAtProjection(p0, u, minS);
            XYZ c1 = PointAtProjection(p0, u, maxS);
            if (c0.DistanceTo(c1) <= 1e-6)
            {
                return null;
            }

            return Line.CreateBound(c0, c1);
        }

        /// <summary>
        /// 在给定方向上根据投影值反算三维点坐标。
        /// </summary>
        private static XYZ PointAtProjection(XYZ anchor, XYZ u, double targetProj)
        {
            // 在方向向量 u 上，根据目标投影值反算点坐标。
            double anchorProj = Dot(anchor, u);
            double d = targetProj - anchorProj;
            return anchor + u.Multiply(d);
        }

        /// <summary>
        /// 向量归一化。
        /// </summary>
        private static XYZ Normalize(XYZ v)
        {
            // 向量归一化；零向量回退到 X 正方向，避免数值异常。
            double len = Math.Sqrt((v.X * v.X) + (v.Y * v.Y) + (v.Z * v.Z));
            if (len < 1e-9)
            {
                return new XYZ(1, 0, 0);
            }

            return new XYZ(v.X / len, v.Y / len, v.Z / len);
        }

        /// <summary>
        /// 计算两个向量的点积。
        /// </summary>
        private static double Dot(XYZ a, XYZ b)
        {
            // 点积：用于投影与夹角计算。
            return (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);
        }
    }
}
