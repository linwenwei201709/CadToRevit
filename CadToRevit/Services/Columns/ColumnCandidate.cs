using Autodesk.Revit.DB;

namespace CadToRevit.Services.Columns
{
    public sealed class ColumnCandidate
    {
        public XYZ Center { get; set; }

        public double WidthFt { get; set; }

        public double DepthFt { get; set; }

        public int SegmentCount { get; set; }
    }
}
