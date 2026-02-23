using System.Collections.Generic;

namespace CadToRevit.Models.Mapping
{
    /// <summary>
    /// 映射行高级设置。
    /// 包含图层覆盖开关、墙识别参数、门窗垂直参数、拓扑参数及 Revit 参数映射。
    /// </summary>
    public sealed class AdvancedSettingsRow
    {
        /// <summary>
        /// 是否启用图层覆盖。
        /// false 时该行大多数识别参数不参与计算，仅使用全局/默认参数。
        /// </summary>
        public bool EnableLayerOverride { get; set; }

        /// <summary>
        /// 是否把当前设置写为该类别默认值（跨图层复用）。
        /// </summary>
        public bool ApplyAsCategoryDefault { get; set; }

        /// <summary>门期望宽度（mm），用于门识别约束。</summary>
        public double? DoorExpectedWidthMm { get; set; }

        /// <summary>最小墙段长度（mm），短于该值的线段会被过滤。</summary>
        public double? WallMinWallLengthMm { get; set; }

        /// <summary>墙厚匹配容差（mm），双线配对时允许偏差。</summary>
        public double? WallThicknessTolMm { get; set; }

        /// <summary>最大允许墙厚（mm），超出后不按墙识别。</summary>
        public double? WallMaxWallThicknessMm { get; set; }

        /// <summary>单线墙默认厚度（mm），仅用于单线补墙。</summary>
        public double? WallDefaultSingleWallThicknessMm { get; set; }

        /// <summary>平行判定角度容差（deg），双线配对与共线处理会使用。</summary>
        public double? WallParallelAngleTolDeg { get; set; }

        /// <summary>端点合并容差（mm），近邻中心线端点会按此阈值合并。</summary>
        public double? WallEndpointMergeTolMm { get; set; }

        /// <summary>弧墙厚度容差（mm），用于弧线墙场景。</summary>
        public double? WallArcThicknessTolMm { get; set; }

        /// <summary>墙高度（mm），创建墙时写入“未连接高度”。</summary>
        public double? WallHeightMm { get; set; }

        /// <summary>墙底部偏移（mm），创建墙时写入底偏移。</summary>
        public double? WallBaseOffsetMm { get; set; }

        /// <summary>是否启用共线延伸修复。</summary>
        public bool? WallEnableExtendCollinear { get; set; }

        /// <summary>共线延伸容差（mm），控制可延伸距离上限。</summary>
        public double? WallExtendCollinearTolMm { get; set; }

        /// <summary>端点聚类容差（mm），用于碎线端点聚类。</summary>
        public double? WallEndpointClusterTolMm { get; set; }

        /// <summary>搜索交点距离（mm），用于延伸到交点。</summary>
        public double? WallExtendSearchTolMm { get; set; }

        /// <summary>重复线容差（mm），小于该差异视为重复线。</summary>
        public double? WallDuplicateTolMm { get; set; }

        /// <summary>角度吸附容差（deg），近正交时自动吸附。</summary>
        public double? WallAngleSnapDeg { get; set; }

        /// <summary>是否启用正交吸附。</summary>
        public bool? WallEnableOrthogonalSnap { get; set; }

        /// <summary>是否启用延伸到交点。</summary>
        public bool? WallEnableExtendToIntersection { get; set; }

        /// <summary>是否启用端点聚类。</summary>
        public bool? WallEnableEndpointClustering { get; set; }

        /// <summary>是否启用重复线去重。</summary>
        public bool? WallEnableDuplicateRemoval { get; set; }

        /// <summary>共线偏移容差（mm），判断两线是否属于同一共线带。</summary>
        public double? WallCollinearOffsetTolMm { get; set; }

        /// <summary>投影延伸容差（mm），限制延伸时的横向偏离。</summary>
        public double? WallExtendProjectionTolMm { get; set; }

        /// <summary>是否使用方向聚类（按方向分组后再聚类）。</summary>
        public bool? WallUseDirectionalClustering { get; set; }

        /// <summary>门高度（mm），门创建时写入高度参数。</summary>
        public double? DoorHeightMm { get; set; }

        /// <summary>门优先使用 Head Height 参数。</summary>
        public bool? DoorPreferHeadHeight { get; set; }

        /// <summary>窗高度（mm），窗创建时写入高度。</summary>
        public double? WindowHeightMm { get; set; }

        /// <summary>窗台高度（mm），窗创建时写入窗台标高。</summary>
        public double? WindowSillHeightMm { get; set; }

        /// <summary>是否优先使用“窗台高度 + 窗高”推算窗顶。</summary>
        public bool? WindowUseSillPlusHeight { get; set; }

        /// <summary>
        /// 连接修复参数（Juncture）。
        /// 控制哪些连接宽度允许/禁止进行拓扑修复。
        /// </summary>
        public JunctureSettings Juncture { get; set; } = new JunctureSettings();

        /// <summary>
        /// Revit 参数映射集合。
        /// 创建完成后会遍历该集合写入元素参数。
        /// </summary>
        public List<ParameterMapping> ParameterMappings { get; set; } = new List<ParameterMapping>();
    }
}
