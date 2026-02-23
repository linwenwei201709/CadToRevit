using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace CadToRevit.Models
{
    public class WindowCandidate
    {
        public int CandidateId { get; set; }

        public List<int> SegmentIds { get; set; } = new List<int>();

        public XYZ CenterPoint { get; set; }

        public XYZ Dir { get; set; }

        public double WidthMm { get; set; }

        public string RuleId { get; set; }

        public double MatchDistMm { get; set; }

        public int HostWallId { get; set; } = -1;

        public string Status { get; set; }

        public string FailReason { get; set; }

        public int CreatedElementId { get; set; } = -1;
    }
}
