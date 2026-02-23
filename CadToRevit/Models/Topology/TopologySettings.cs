using System.Runtime.Serialization;

namespace CadToRevit.Models.Topology
{
    [DataContract]
    public class TopologySettings
    {
        [DataMember(Name = "EndpointClusterTolMm")]
        public double EndpointClusterTolMm { get; set; } = 15.0;

        [DataMember(Name = "ExtendSearchTolMm")]
        public double ExtendSearchTolMm { get; set; } = 30.0;

        [DataMember(Name = "DuplicateTolMm")]
        public double DuplicateTolMm { get; set; } = 6.0;

        [DataMember(Name = "AngleSnapDeg")]
        public double AngleSnapDeg { get; set; } = 0.5;

        [DataMember(Name = "EnableOrthogonalSnap")]
        public bool EnableOrthogonalSnap { get; set; } = true;

        [DataMember(Name = "EnableExtendToIntersection")]
        public bool EnableExtendToIntersection { get; set; } = true;

        [DataMember(Name = "EnableEndpointClustering")]
        public bool EnableEndpointClustering { get; set; } = true;

        [DataMember(Name = "EnableDuplicateRemoval")]
        public bool EnableDuplicateRemoval { get; set; } = true;

        [DataMember(Name = "EnableExtendCollinear")]
        public bool EnableExtendCollinear { get; set; } = false;

        [DataMember(Name = "ExtendCollinearTolMm")]
        public double ExtendCollinearTolMm { get; set; } = 150.0;

        [DataMember(Name = "CollinearOffsetTolMm")]
        public double CollinearOffsetTolMm { get; set; } = 30.0;

        [DataMember(Name = "ExtendProjectionTolMm")]
        public double ExtendProjectionTolMm { get; set; } = 80.0;

        [DataMember(Name = "UseDirectionalClustering")]
        public bool UseDirectionalClustering { get; set; } = false;
    }
}
