using Autodesk.Revit.DB;
using CadToRevit.Services;

namespace CadToRevit.Models
{
    public class WallCenterlineCandidate
    {
        public Line CenterLine { get; set; }

        public double ThicknessMm { get; set; }

        public CadSegment SideA { get; set; }

        public CadSegment SideB { get; set; }

        public double OverlapLengthMm { get; set; }
    }
}
