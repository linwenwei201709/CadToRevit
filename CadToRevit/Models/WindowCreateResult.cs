using System.Collections.Generic;

namespace CadToRevit.Models
{
    public class WindowCreateResult
    {
        public int TotalCandidates { get; set; }

        public int CreatedCount { get; set; }

        public int SkippedCount { get; set; }

        public int WidthSetSuccessCount { get; set; }

        public int WidthSetFailedCount { get; set; }

        public int HeightSetSuccessCount { get; set; }

        public int HeightSetFailedCount { get; set; }

        public string WindowSymbolName { get; set; }

        public string JsonLogPath { get; set; }

        public string CsvLogPath { get; set; }

        public Dictionary<string, int> SkipByReason { get; } = new Dictionary<string, int>();
    }
}
