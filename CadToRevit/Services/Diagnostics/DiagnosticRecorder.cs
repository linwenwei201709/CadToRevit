using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CadToRevit.Models;
using CadToRevit.Models.Scoring;
using CadToRevit.Models.Units;

namespace CadToRevit.Services.Diagnostics
{
    public static class DiagnosticRecorder
    {
        private const string FixedOutputRoot = @"D:\EMSDRevitPlugs\Solution\CadToRevit\CadToRevit\LOG";

        private static string ResolveOutputRoot()
        {
            return FixedOutputRoot;
        }

        public static string AppendDebug(string message)
        {
            try
            {
                string root = ResolveOutputRoot();
                Directory.CreateDirectory(root);
                string logPath = Path.Combine(root, "mvp1_debug_" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + (message ?? string.Empty) + Environment.NewLine;
                File.AppendAllText(logPath, line, Encoding.UTF8);
                return logPath;
            }
            catch
            {
                return string.Empty;
            }
        }

        public static string Write(
            UnitContext unitContext,
            IEnumerable<WallLayerCandidate> candidates,
            IEnumerable<string> selectedLayers,
            WallRecognitionResult recognition,
            int createdWallCount,
            IEnumerable<string> failureReasons)
        {
            string root = ResolveOutputRoot();
            Directory.CreateDirectory(root);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string jsonPath = Path.Combine(root, "mvp1_wall_diag_" + stamp + ".json");
            string txtPath = Path.Combine(root, "mvp1_wall_diag_" + stamp + ".txt");

            string json = BuildJson(unitContext, candidates, selectedLayers, recognition, createdWallCount, failureReasons);
            string txt = BuildTxt(unitContext, candidates, selectedLayers, recognition, createdWallCount, failureReasons);
            File.WriteAllText(jsonPath, json, Encoding.UTF8);
            File.WriteAllText(txtPath, txt, Encoding.UTF8);
            return jsonPath;
        }

        private static string BuildJson(
            UnitContext unitContext,
            IEnumerable<WallLayerCandidate> candidates,
            IEnumerable<string> selectedLayers,
            WallRecognitionResult recognition,
            int createdWallCount,
            IEnumerable<string> failureReasons)
        {
            recognition = recognition ?? new WallRecognitionResult();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"unit\": \"" + Escape(unitContext == null ? "" : unitContext.SourceUnit.ToString()) + "\",");
            sb.AppendLine("  \"scaleToFeet\": " + (unitContext == null ? 1.0 : unitContext.ScaleToFeet).ToString("F8") + ",");
            sb.AppendLine("  \"selectedLayers\": [" + string.Join(", ", (selectedLayers ?? Enumerable.Empty<string>()).Select(x => "\"" + Escape(x) + "\"")) + "],");
            sb.AppendLine("  \"centerlineCount\": " + recognition.Centerlines.Count + ",");
            sb.AppendLine("  \"mergedWalls\": " + recognition.MergedWalls + ",");
            sb.AppendLine("  \"refinedWalls\": " + recognition.RefinedWalls + ",");
            sb.AppendLine("  \"clusteredEndpointCount\": " + recognition.ClusteredEndpointCount + ",");
            sb.AppendLine("  \"extendedEndpointCount\": " + recognition.ExtendedEndpointCount + ",");
            sb.AppendLine("  \"duplicateRemovedCount\": " + recognition.DuplicateRemovedCount + ",");
            sb.AppendLine("  \"offAxisSnappedCount\": " + recognition.OffAxisSnappedCount + ",");
            sb.AppendLine("  \"createdWallCount\": " + createdWallCount + ",");
            sb.AppendLine("  \"failureReasons\": [" + string.Join(", ", (failureReasons ?? Enumerable.Empty<string>()).Select(x => "\"" + Escape(x) + "\"")) + "]");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string BuildTxt(
            UnitContext unitContext,
            IEnumerable<WallLayerCandidate> candidates,
            IEnumerable<string> selectedLayers,
            WallRecognitionResult recognition,
            int createdWallCount,
            IEnumerable<string> failureReasons)
        {
            recognition = recognition ?? new WallRecognitionResult();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Unit: " + (unitContext == null ? "(null)" : unitContext.SourceUnit.ToString()));
            sb.AppendLine("ScaleToFeet: " + (unitContext == null ? 1.0 : unitContext.ScaleToFeet).ToString("F8"));
            sb.AppendLine("SelectedLayers: " + string.Join(", ", selectedLayers ?? Enumerable.Empty<string>()));
            sb.AppendLine("CenterlineCount: " + recognition.Centerlines.Count);
            sb.AppendLine("MergedWalls: " + recognition.MergedWalls);
            sb.AppendLine("RefinedWalls: " + recognition.RefinedWalls);
            sb.AppendLine("ClusteredEndpointCount: " + recognition.ClusteredEndpointCount);
            sb.AppendLine("ExtendedEndpointCount: " + recognition.ExtendedEndpointCount);
            sb.AppendLine("DuplicateRemovedCount: " + recognition.DuplicateRemovedCount);
            sb.AppendLine("OffAxisSnappedCount: " + recognition.OffAxisSnappedCount);
            sb.AppendLine("CreatedWallCount: " + createdWallCount);
            sb.AppendLine("FailureReasons: " + string.Join(" | ", failureReasons ?? Enumerable.Empty<string>()));
            sb.AppendLine();
            sb.AppendLine("Candidates:");
            foreach (WallLayerCandidate c in candidates ?? Enumerable.Empty<WallLayerCandidate>())
            {
                sb.AppendLine(c.RawLayerName + " => score=" + c.Score.ToString("F2") + ", seg=" + c.SegmentCount);
            }

            return sb.ToString();
        }

        private static string Escape(string s)
        {
            if (s == null)
            {
                return "";
            }

            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
