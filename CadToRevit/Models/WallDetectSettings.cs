namespace CadToRevit.Models
{
    /// <summary>
    /// 双线墙检测参数（内部单位：英尺，角度：度）。
    /// </summary>
    public class WallDetectSettings
    {
        /// <summary>目标墙厚（ft），用于筛选双线配对。</summary>
        public double TargetThicknessFt { get; set; } = 0.656168;

        /// <summary>墙厚容差（ft）。</summary>
        public double ThicknessTolFt { get; set; } = 0.032808;

        /// <summary>平行判定角度容差（deg）。</summary>
        public double ParallelAngleTolDeg { get; set; } = 2.0;

        /// <summary>最小重叠长度（ft），防止短接触误匹配。</summary>
        public double MinOverlapFt { get; set; } = 0.984252;
    }
}
