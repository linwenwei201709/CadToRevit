namespace CadToRevit.Models
{
    /// <summary>
    /// 垂直参数设置（单位：mm）。
    /// 控制墙/门/窗创建时的高度、标高偏移及优先策略。
    /// </summary>
    public sealed class VerticalDimensionSettings
    {
        /// <summary>墙高度（未连接高度）。</summary>
        public double WallHeightMm { get; set; } = 3000.0;

        /// <summary>墙底部偏移。</summary>
        public double WallBaseOffsetMm { get; set; } = 0.0;

        /// <summary>门高度。</summary>
        public double DoorHeightMm { get; set; } = 2100.0;

        /// <summary>门头高度（Head Height）。</summary>
        public double DoorHeadHeightMm { get; set; } = 2100.0;

        /// <summary>
        /// 门高度参数优先策略。
        /// true：优先写 Head Height；false：优先写 Height。
        /// </summary>
        public bool PreferHeadHeightForDoor { get; set; } = true;

        /// <summary>窗高。</summary>
        public double WindowHeightMm { get; set; } = 1500.0;

        /// <summary>窗台高度。</summary>
        public double WindowSillHeightMm { get; set; } = 900.0;

        /// <summary>窗顶高度（Head Height）。</summary>
        public double WindowHeadHeightMm { get; set; } = 2400.0;

        /// <summary>
        /// 窗参数优先策略。
        /// true：优先按“窗台 + 窗高”推算；false：优先直接写窗顶高度。
        /// </summary>
        public bool PreferSillPlusHeight { get; set; } = true;
    }
}
