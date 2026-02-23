using System;
using System.Collections.Generic;

namespace CadToRevit.Models.Cad
{
    public sealed class CadDataset
    {
        public List<Services.CadSegment> Segments { get; set; } = new List<Services.CadSegment>();

        public Dictionary<string, List<Services.CadSegment>> SegmentsByRawLayer { get; set; }
            = new Dictionary<string, List<Services.CadSegment>>(StringComparer.OrdinalIgnoreCase);
    }
}
