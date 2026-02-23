using System.Collections.Generic;

namespace CadToRevit.Models.Mapping
{
    public sealed class AdvancedSettingsRow
    {
        public bool EnableLayerOverride { get; set; }

        public bool ApplyAsCategoryDefault { get; set; }

        public double? DoorExpectedWidthMm { get; set; }

        public double? WallMinWallLengthMm { get; set; }

        public double? WallThicknessTolMm { get; set; }

        public double? WallMaxWallThicknessMm { get; set; }

        public double? WallDefaultSingleWallThicknessMm { get; set; }

        public double? WallParallelAngleTolDeg { get; set; }

        public double? WallEndpointMergeTolMm { get; set; }

        public double? WallArcThicknessTolMm { get; set; }

        public double? WallHeightMm { get; set; }

        public double? WallBaseOffsetMm { get; set; }

        public bool? WallEnableExtendCollinear { get; set; }

        public double? WallExtendCollinearTolMm { get; set; }

        public double? WallEndpointClusterTolMm { get; set; }

        public double? WallExtendSearchTolMm { get; set; }

        public double? WallDuplicateTolMm { get; set; }

        public double? WallAngleSnapDeg { get; set; }

        public bool? WallEnableOrthogonalSnap { get; set; }

        public bool? WallEnableExtendToIntersection { get; set; }

        public bool? WallEnableEndpointClustering { get; set; }

        public bool? WallEnableDuplicateRemoval { get; set; }

        public double? WallCollinearOffsetTolMm { get; set; }

        public double? WallExtendProjectionTolMm { get; set; }

        public bool? WallUseDirectionalClustering { get; set; }

        public double? DoorHeightMm { get; set; }

        public bool? DoorPreferHeadHeight { get; set; }

        public double? WindowHeightMm { get; set; }

        public double? WindowSillHeightMm { get; set; }

        public bool? WindowUseSillPlusHeight { get; set; }

        public JunctureSettings Juncture { get; set; } = new JunctureSettings();

        public List<ParameterMapping> ParameterMappings { get; set; } = new List<ParameterMapping>();
    }
}
