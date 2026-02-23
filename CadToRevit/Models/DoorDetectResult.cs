using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace CadToRevit.Models
{
    public class DoorDetectResult
    {
        public List<DoorCandidate> Candidates { get; set; } = new List<DoorCandidate>();

        public int DoorSegmentsTotal { get; set; }

        public int Rule1Count { get; set; }

        public int Rule2Count { get; set; }

        public int Rule3Count { get; set; }

        public int MergedCandidateCount { get; set; }

        public int MatchedCount { get; set; }

        public int UnmatchedCount { get; set; }

        public int WidthRange650To800 { get; set; }

        public int WidthRange800To1000 { get; set; }

        public int WidthRange1000To1200 { get; set; }

        public int ArcSegmentsTotal { get; set; }

        public int ArcCountOnDoorLayer { get; set; }

        public List<string> EnabledRules { get; set; } = new List<string>();

        public string JsonLogPath { get; set; }

        public string CsvLogPath { get; set; }
    }
}
