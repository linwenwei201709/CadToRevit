namespace CadToRevit.Models.Scoring
{
    /// <summary>
    /// 墙图层评分候选项。
    /// 用于 Analyze 阶段对“可能是墙的图层”进行排序。
    /// </summary>
    public sealed class WallLayerCandidate
    {
        /// <summary>CAD 原始图层名。</summary>
        public string RawLayerName { get; set; }

        /// <summary>综合得分（越高越可能是墙图层）。</summary>
        public double Score { get; set; }

        /// <summary>该图层有效线段数。</summary>
        public int SegmentCount { get; set; }

        /// <summary>检测到的平行双线对数量。</summary>
        public int ParallelPairCount { get; set; }

        /// <summary>厚度分布峰值（英尺）。</summary>
        public double ThicknessPeakFeet { get; set; }

        /// <summary>厚度峰值强度（峰值可信度）。</summary>
        public double PeakStrength { get; set; }

        /// <summary>长线段占比（0~1）。</summary>
        public double LongSegRatio { get; set; }

        /// <summary>连通性得分（图层线段网络连续程度）。</summary>
        public double ConnectivityScore { get; set; }

        /// <summary>名称提示得分（图层名包含 WALL/CORE 等关键词）。</summary>
        public double NameHintScore { get; set; }

        /// <summary>评分说明文本（调试/日志用）。</summary>
        public string Notes { get; set; }
    }
}
