using System.Collections.Generic;
using CadToRevit.Models;

namespace CadToRevit.Services.Rules
{
    public interface IDoorCandidateRule
    {
        string Name { get; }

        IEnumerable<DoorCandidate> GenerateCandidates(List<CadSegment> doorSegments, DoorDetectSettings settings);
    }
}
