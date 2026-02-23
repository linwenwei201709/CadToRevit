using System.Collections.Generic;

namespace CadToRevit.Models
{
    public class DoorCreateResult
    {
        public int DoorCandidates { get; set; }

        public int CreatedDoors { get; set; }

        public int SkippedDoors { get; set; }

        public int HeightSetSuccessCount { get; set; }

        public int HeightSetFailedCount { get; set; }

        public string DoorSymbolName { get; set; }

        public List<string> SkipReasons { get; set; } = new List<string>();
    }
}
